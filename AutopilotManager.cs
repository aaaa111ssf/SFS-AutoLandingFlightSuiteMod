using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HoverLanderMod.Settings;
using HoverLanderMod.UI;
using SFS;
using SFS.Parts;
using SFS.Parts.Modules;
using SFS.Variables;
using SFS.World;
using SFS.WorldBase;
using UITools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HoverLanderMod;

public class AutopilotManager : MonoBehaviour
{
	public enum State
	{
		Idle,
		WaitingDescent,
		Orienting,
		Waiting,
		Burning,
		Hovering,
		Landing,
		ReturnRaiseOrienting,
		ReturnRaising,
		ReturnCoastingToApex,
		ReturnTargetOrienting,
		ReturnTargetCorrecting
	}

	public static readonly HashSet<Rocket> ActiveRockets = new HashSet<Rocket>();

	// 自动选择已移除：所有可见模式均由玩家明确选择，避免不透明的模式切换影响点火窗口。
	public static readonly string[] ModeNames = new string[7] { "默认", "自杀式点火", "返厂回收", "恒速下降", "悬停着陆", "阶梯式下降", "余量自杀式点火" };

	private Rocket _rocket;

	private WorldLocation _worldLocation;

	private Rigidbody2D _rb2d;

	private bool[] _engineStates;

	private int _hoverStableTicks;

	private bool _legsDeployed;

	private float _initialMass;

	private LandingMode _selectedMode = LandingMode.Default;

	private LandingMode _resolvedMode = LandingMode.Default;

	// _lastAltitude 为火箭外接半径扣除后的控制净空；海拔和原始地形净空单独保留用于显示与接地判定。
	private float _lastAltitude;
	private float _lastSeaLevelAltitude;
	private float _lastTerrainClearance;
	private float _lastRocketSizeRadius;

	private float _lastVertSpeed;

	private float _lastHorizSpeed;

	private float _lastThrottle;

	// 高级参数窗口使用的实时遥测：世界坐标、速度分量及由当前状态估算的二体轨道要素。
	private Vector2 _lastWorldPosition;
	private Vector2 _lastWorldVelocity;
	private float _lastRadialVelocity;
	private float _lastTangentialVelocity;
	private float _lastTotalSpeed;
	private float _lastRadius;
	private float _lastPositionAngleDegrees;
	private float _lastVelocityAngleDegrees;
	private bool _orbitTelemetryValid;
	private float _orbitEccentricity;
	private float _orbitSpecificEnergy;
	private float _orbitSemiLatusRectum;
	private float _orbitApoapsisAltitude;
	private float _orbitPeriapsisAltitude;
	private float _orbitTrueAnomalyDegrees;
	private float _returnFormulaAngleErrorRadians;
	private float _returnFormulaRadialDvEstimate;
	private float _returnFormulaRetrogradeDvEstimate;
	private float _returnFormulaCombinedDvEstimate;

	private double _lastTargetDist;

	private State _state = State.Idle;

	// 返厂回收仅在火箭抵达（或再次抵达）轨道半拱点后启用横向制导，避免在上升段把近地点压入地面。
	private bool _returnTargetArmed;
	// ZIP 参考公式返厂：在半拱点使用径向 Δv 与必要逆向 Δv 的合成点火。
	private bool _returnUsingFormulaGuidance;
	private int _formulaBurnTicks;
	private int _formulaBurnDurationTicks;
	private float _formulaBurnDeltaV;
	private Vector2 _formulaBurnDirection;
	private float _formulaTrueAnomalyDegrees;
	private float _formulaLandingErrorDegrees;
	private float _formulaRadialDeltaV;
	private float _formulaRetrogradeDeltaV;
	private int _returnRaiseTicks;
	private int _returnCorrectionTicks;
	private int _returnAlignmentTicks;
	private int _returnCorrectionPasses;
	private int _returnAeroImpactStableSamples;
	private int _returnTouchdownStableTicks;
	private int _landingTouchdownStableTicks;
	private bool _highSpeedBrakeActive;
	private Vector2 _returnAeroImpact;
	private bool _returnAeroImpactValid;
	private bool _returnAeroTrajectoryDetected;
	private float _returnAeroImpactRefreshTime;
	private string _returnDiagnosticMessage = "返厂诊断未启动";
	private string _lastReturnDiagnosticLog = string.Empty;
	private float _nextReturnDiagnosticLogTime;
	private bool _returnSawAscent;
	private float _returnPhaseErrorDegrees;
	private float _returnAeroImpactDistanceMeters;
	private Vector2 _returnCorrectionUp;
	private float _returnApexPeakAltitude;
	private int _returnApexDeclineTicks;
	private bool _returnApexWatchActive;
	private double _returnTargetApoapsisAltitude;
	private const float ReturnApexRadialSpeed = 0.75f;
	private const float ReturnApexDropThreshold = 0.25f;
	private const int ReturnApexConfirmTicks = 2;
	private const float ReturnMinimumApoapsisAltitude = 10000f;
	private const float ReturnApoapsisAltitudeMargin = 5000f;
	private const float ReturnTargetImpactDistanceMeters = 700f;
	private const int ReturnRaiseTimeoutTicks = 9000;
	// 单次脉冲必须小于落点预测的响应周期，避免一轮推进跨越 700 m 容差而产生反复过冲。
	private const int ReturnCorrectionPulseTicks = 120;
	private const int ReturnAlignmentTimeoutTicks = 20;
	private const int ReturnCorrectionMaxPasses = 12;
	private const float ReturnCorrectionMinimumThrottle = 0.85f;
	private const float ReturnGuidanceBaseLeadDegrees = 18f;
	private const float ReturnGuidanceMaxLeadDegrees = 35f;
	private const float ReturnFinalLandingSpeed = 0.7f;
	// 返厂横向修正结束时火箭通常仍偏向切向；末段使用更快转向并预留刹车高度，防止对齐完成前错过制动窗口。
	private const float ReturnFinalAlignmentMinAngularVelocity = 45f;
	private const float ReturnFinalAlignmentControlGain = 0.65f;
	private const float ReturnFinalMinimumBrakeReserve = 120f;
	private const float ReturnFinalBrakeReserveSeconds = 2.5f;
	// 返厂末段先用有限倾角逆向消除侧向速度；低空时保持近悬停，直到横向速度落入安全范围。
	// 返厂接地安全门限：横向 ≤0.8 m/s、向下速度 ≤1.0 m/s，并持续控油到贴地。
	private const float ReturnFinalLateralSafeSpeed = 0.8f;
	private const float ReturnFinalVerticalSafeSpeed = 1.0f;
	private const float ReturnFinalTouchdownAltitude = 0.1f;
	private const float ReturnFinalTerrainContactMargin = 0.15f;
	private const int ReturnFinalTouchdownStableTicksRequired = 5;
	private const float ReturnFinalTerminalHoldAltitude = 2f;
	private const float ReturnFinalTerminalTargetSpeed = 0.35f;
	private const float ReturnFinalTerminalMinHoverFraction = 0.9f;
	private const float ReturnFinalLateralMaxTiltDegrees = 32f;
	private const float ReturnCorrectionLateralBrakeMaxWeight = 0.24f;
	private const float ReturnFinalImpactCorrectionMaxWeight = 0.18f;
	private const float ReturnFinalImpactCorrectionSoftBandMeters = 250f;
	private const float ReturnFinalLateralHoldAltitude = 250f;
	private const float ReturnFinalLateralHoldDescentSpeed = 0.25f;
	private const float ReturnFinalApproachAltitude = 15f;
	private const int ReturnAeroImpactStableSamplesRequired = 3;
	private const int ReturnAeroImpactDefaultIterations = 25000;
	private const float ReturnAeroImpactRefreshSeconds = 0.25f;
	// 所有下降模式共用的着陆保护：提前进入闭环，最后两米保持接近悬停推力到真实接地。
	private const float UniversalIgnitionLeadSeconds = 2.2f;
	private const float UniversalIgnitionMinimumReserve = 30f;
	private const float UniversalApproachAltitude = 20f;
	private const float UniversalTerminalHoldAltitude = 2f;
	private const float UniversalTerminalTargetSpeed = 0.35f;
	private const float UniversalTerminalMinHoverFraction = 0.9f;
	private const float UniversalTouchdownAltitude = 0.1f;
	private const float UniversalTerrainContactMargin = 0.15f;
	private const float UniversalLateralSafeSpeed = 0.8f;
	private const float UniversalVerticalSafeSpeed = 1f;
	private const int UniversalTouchdownStableTicksRequired = 5;
	private const float UniversalEmergencyBrakeSpeed = 20f;
	private const float UniversalEmergencyBrakeTargetSpeed = 8f;
	private const float UniversalEmergencyBrakeReleaseSpeed = 12f;
	private const float UniversalBrakeEnvelopeSafety = 0.58f;
	private const float FormulaApexWindowDegrees = 5f;
	private const float FormulaPeriapsisSafetyMargin = 100f;
	private const float FormulaSafePeriapsisAltitude = 2000f;
	private const float FormulaPeriapsisBurnAltitude = 5000f;
	private const float FormulaMinimumDeltaV = 0.25f;
	private const float FormulaMaximumDeltaVPerBurn = 40f;
	private const int FormulaMaximumCorrectionPasses = 3;

	// 所有着陆模式共用的控制参数。控制器以“向下速度为正”的 SFS 速度约定工作。
	private const float VerticalResponseTime = 0.35f;
	private const float MinimumControllableDecel = 0.05f;
	private const float TerminalControlAltitude = 8f;

	private const float OrientTolerance = 5f;

	public static AutopilotManager Main { get; private set; }

	public State CurrentState => _state;

	public float CurrentAltitude => _lastAltitude;

	public float CurrentSeaLevelAltitude => _lastSeaLevelAltitude;

	public float CurrentTerrainClearance => _lastTerrainClearance;

	public float CurrentRocketSizeRadius => _lastRocketSizeRadius;

	public float CurrentVertSpeed => _lastVertSpeed;

	public float CurrentHorizontalSpeed => _lastHorizSpeed;

	public float CurrentThrottle => Mathf.Clamp01(_lastThrottle);

	public Vector2 CurrentWorldPosition => _lastWorldPosition;

	public Vector2 CurrentWorldVelocity => _lastWorldVelocity;

	public float CurrentRadialVelocity => _lastRadialVelocity;

	public float CurrentTangentialVelocity => _lastTangentialVelocity;

	public float CurrentTotalSpeed => _lastTotalSpeed;

	public float CurrentRadius => _lastRadius;

	public float CurrentPositionAngleDegrees => _lastPositionAngleDegrees;

	public float CurrentVelocityAngleDegrees => _lastVelocityAngleDegrees;

	public bool OrbitTelemetryValid => _orbitTelemetryValid;

	public float OrbitEccentricity => _orbitEccentricity;

	public float OrbitSpecificEnergy => _orbitSpecificEnergy;

	public float OrbitSemiLatusRectum => _orbitSemiLatusRectum;

	public float OrbitApoapsisAltitude => _orbitApoapsisAltitude;

	public float OrbitPeriapsisAltitude => _orbitPeriapsisAltitude;

	public float OrbitTrueAnomalyDegrees => _orbitTrueAnomalyDegrees;

	public float ReturnFormulaAngleErrorRadians => _returnFormulaAngleErrorRadians;

	public float ReturnFormulaRadialDvEstimate => _returnFormulaRadialDvEstimate;

	public float ReturnFormulaRetrogradeDvEstimate => _returnFormulaRetrogradeDvEstimate;

	public float ReturnFormulaCombinedDvEstimate => _returnFormulaCombinedDvEstimate;

	public float ReturnAeroImpactErrorDegrees => _returnPhaseErrorDegrees;

	public float ReturnAeroImpactDistanceMeters => _returnAeroImpactDistanceMeters;

	public Vector2 ReturnAeroImpactPosition => _returnAeroImpact;

	public int ReturnCorrectionPasses => _returnCorrectionPasses;

	public int ReturnAeroImpactStableSamples => _returnAeroImpactStableSamples;

	public Vector2 ReturnCorrectionDirection => _returnCorrectionUp;

	public bool ReturnTargetArmed => _returnTargetArmed;

	public bool UsesFormulaReturnGuidance => _returnUsingFormulaGuidance;

	public string ReturnGuidanceAlgorithmName => (_state == State.Idle ? ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm == 1 : _returnUsingFormulaGuidance) ? "公式半拱点返厂" : "Aero Trajectory 返厂";

	public float FormulaTrueAnomalyDegrees => _formulaTrueAnomalyDegrees;

	public float FormulaLandingErrorDegrees => _formulaLandingErrorDegrees;

	public float FormulaRadialDeltaV => _formulaRadialDeltaV;

	public float FormulaRetrogradeDeltaV => _formulaRetrogradeDeltaV;

	public float FormulaBurnDeltaV => _formulaBurnDeltaV;

	public int FormulaBurnProgressTicks => _formulaBurnTicks;

	public int FormulaBurnDurationTicks => _formulaBurnDurationTicks;

	public float ReturnTargetApoapsisAltitude => (float)_returnTargetApoapsisAltitude;

	public float ReturnApexPeakAltitude => _returnApexPeakAltitude;

	public int ReturnCorrectionPulseProgressTicks => _returnCorrectionTicks;

	public int ReturnAlignmentTicks => _returnAlignmentTicks;

	public bool ReturnAeroTrajectoryDetected => _returnAeroTrajectoryDetected;

	public bool ReturnAeroImpactValid => _returnAeroImpactValid;

	public string ReturnDiagnosticMessage => _returnDiagnosticMessage;

	public double TargetDistance => _lastTargetDist;

	public bool LegsDeployed => _legsDeployed;

	public LandingMode SelectedMode => _selectedMode;

	public LandingMode ResolvedMode => _resolvedMode;

	private void Awake()
	{
		if ((Object)(object)Main != (Object)null && (Object)(object)Main != (Object)(object)this)
		{
			Object.Destroy((Object)(object)((Component)this).gameObject);
		}
		else
		{
			Main = this;
		}
	}

	private void Update()
	{
		HandleKeyboardInput();
		HoverLanderUI.UpdateDisplay();
	}

	private void FixedUpdate()
	{
		// 高级参数窗口在待机时也需要实时显示玩家火箭的飞行与轨道数据。
		if (!RefreshReferences())
		{
			return;
		}
		Location value = _worldLocation.Value;
		if ((Object)(object)value.planet == (Object)null)
		{
			Log("不在行星附近，自动取消");
			Deactivate();
			return;
		}
			// Location.Height 是从海平面/行星基准半径计算的海拔；GetTerrainHeight(true) 是相对地形（含海面钳制）的原始净空。
			// 控制器使用“净空 - 火箭尺寸半径”，而停机必须直接读取原始地形净空，不能只依赖被 Clamp 的控制高度。
			float sizeRadius = ((Player)_rocket).GetSizeRadius();
			// Height 本身等价于 Radius - planet.Radius；显式用半径差复核并在异常帧回退，
			// 防止 Location.Height/地形缓存短暂无效时主窗口出现错误海拔或接地误判。
			float radialSeaLevelAltitude = (float)(value.Radius - value.planet.Radius);
			float seaLevelAltitude = (float)value.Height;
			if (float.IsNaN(seaLevelAltitude) || float.IsInfinity(seaLevelAltitude) || Mathf.Abs(seaLevelAltitude - radialSeaLevelAltitude) > 1f)
			{
				seaLevelAltitude = radialSeaLevelAltitude;
			}
			float terrainClearance = (float)value.GetTerrainHeight(true);
			if (float.IsNaN(terrainClearance) || float.IsInfinity(terrainClearance))
			{
				terrainClearance = seaLevelAltitude;
			}
			float num = Mathf.Max(terrainClearance - sizeRadius, 0f);
		float num2 = 0f - (float)value.VerticalVelocity;
		Double2 value2 = ((Obs<Double2>)(object)_worldLocation.position).Value;
		Double2 value3 = ((Obs<Double2>)(object)_worldLocation.velocity).Value;
		Double2 gravity = value.planet.GetGravity(value2);
		float gravity2 = Mathf.Max((float)gravity.magnitude, 0.01f);
		float thrustAccel = GetThrustAccel();
		Vector2 val = default(Vector2);
		val = new Vector2((float)value2.x, (float)value2.y);
		Vector2 normalized = val.normalized;
		Vector2 val2 = default(Vector2);
		val2 = new Vector2((float)value3.x, (float)value3.y);
		Vector2 val3 = val2 - Vector2.Dot(val2, normalized) * normalized;
		float magnitude = val3.magnitude;
		float num3 = Vector2.Dot(val2, normalized);
		_lastAltitude = num;
		_lastSeaLevelAltitude = seaLevelAltitude;
		_lastTerrainClearance = terrainClearance;
		_lastRocketSizeRadius = sizeRadius;
		_lastVertSpeed = num2;
		_lastHorizSpeed = magnitude;
		UpdateAdvancedTelemetry(val, val2, normalized, num3, magnitude, (float)value.planet.Radius, gravity2);
		if (_state == State.Idle)
		{
			return;
		}
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		if (settings.UseTarget || _resolvedMode == LandingMode.ReturnToLaunch)
		{
			Vector2 navigationTarget = GetNavigationTarget();
			Vector2 val4 = val - navigationTarget;
			_lastTargetDist = val4.magnitude;
		}
		else
		{
			_lastTargetDist = 0.0;
		}
		float num4 = 0f;
		bool oriented = true;
		bool returnGuidanceState = _state == State.ReturnCoastingToApex || _state == State.ReturnTargetOrienting || _state == State.ReturnTargetCorrecting;
		if (num > 20f || _state == State.Orienting || returnGuidanceState)
		{
			Vector2 val5 = ComputeDesiredUp(val3, magnitude, normalized, value3);
			float num5 = Vector2.SignedAngle(Vector2.up, val5);
			num4 = Mathf.DeltaAngle(_rb2d.rotation, num5);
			bool returnGuidanceManeuver = _state == State.ReturnCoastingToApex || _state == State.ReturnTargetOrienting || _state == State.ReturnTargetCorrecting;
			bool returnFinalDescent = _resolvedMode == LandingMode.ReturnToLaunch && !_returnTargetArmed && (_state == State.Burning || _state == State.Landing);
			float maxAngularVel = returnGuidanceManeuver ? Mathf.Min(settings.MaxAngularVel, 18f) : (returnFinalDescent ? Mathf.Max(settings.MaxAngularVel, ReturnFinalAlignmentMinAngularVelocity) : settings.MaxAngularVel);
			float controlGain = returnGuidanceManeuver ? 0.12f : (returnFinalDescent ? ReturnFinalAlignmentControlGain : 0.3f);
			float desiredAngularVelocity = Mathf.Clamp(num4 * controlGain, -maxAngularVel, maxAngularVel);
			float blend = returnGuidanceManeuver ? 0.18f : (returnFinalDescent ? 0.65f : 0.45f);
			_rb2d.angularVelocity = Mathf.Lerp(_rb2d.angularVelocity, desiredAngularVelocity, blend);
			if (returnGuidanceManeuver && Mathf.Abs(num4) < 1.5f && Mathf.Abs(_rb2d.angularVelocity) < 2f)
			{
				_rb2d.angularVelocity = 0f;
			}
			oriented = Mathf.Abs(num4) < (returnGuidanceManeuver ? 2f : (returnFinalDescent ? 4f : 5f)) && Mathf.Abs(_rb2d.angularVelocity) < (returnGuidanceManeuver ? 3f : maxAngularVel);
		}
		else
		{
			num4 = Mathf.DeltaAngle(_rb2d.rotation, 0f);
			_rb2d.angularVelocity = Mathf.Clamp(num4 * 0.2f, -10f, 10f);
		}
		if (_state == State.WaitingDescent || _state == State.Orienting || _state == State.Waiting)
		{
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
			_lastThrottle = 0f;
		}
		CheckDeployLegs(num);
		switch (_state)
		{
			case State.WaitingDescent:
				if (_resolvedMode == LandingMode.ReturnToLaunch)
				{
					if (_returnUsingFormulaGuidance)
					{
						HandleFormulaReturnWaiting();
					}
					else if (HasPassedReturnApex(num))
					{
						_state = State.ReturnTargetOrienting;
						Log("返厂回收：已确认过半拱点，开始稳定调整发射场落点");
					}
				}
			else if (num3 <= 0f || num < 500f)
			{
				_state = State.Orienting;
				Log("已过最高点，开始姿态对齐");
			}
			break;
			case State.ReturnRaiseOrienting:
				if (_returnUsingFormulaGuidance)
				{
					HandleFormulaRaiseOrienting(oriented);
				}
				else
				{
					HandleReturnRaiseOrienting(oriented);
				}
				break;
			case State.ReturnRaising:
				if (_returnUsingFormulaGuidance)
				{
					HandleFormulaRaising();
				}
				else
				{
					HandleReturnRaising(num3);
				}
				break;
			case State.ReturnCoastingToApex:
				if (_returnUsingFormulaGuidance)
				{
					HandleFormulaCoastingToApex();
				}
				else
				{
					HandleReturnCoastingToApex(num);
				}
				break;
			case State.ReturnTargetOrienting:
				if (_returnUsingFormulaGuidance)
				{
					HandleFormulaTargetOrienting(oriented);
				}
				else
				{
					HandleReturnTargetOrienting(oriented);
				}
				break;
			case State.ReturnTargetCorrecting:
				if (_returnUsingFormulaGuidance)
				{
					HandleFormulaTargetCorrecting();
				}
				else
				{
					HandleReturnTargetCorrecting();
				}
				break;
		case State.Orienting:
			HandleOrienting(oriented, num, num3);
			break;
		case State.Waiting:
			HandleWaiting(num, num2, gravity2, thrustAccel, num4);
			break;
		case State.Burning:
			HandleBurningByMode(num, num2, gravity2, thrustAccel, num4, val3, magnitude, normalized, value2);
			break;
		case State.Hovering:
			HandleHovering(num, num2, gravity2, thrustAccel, num4);
			break;
		case State.Landing:
			HandleLandingByMode(num, num2, gravity2, thrustAccel, num4);
			break;
		}
	}

	private void UpdateAdvancedTelemetry(Vector2 position, Vector2 velocity, Vector2 radialUp, float radialVelocity, float horizontalSpeed, float planetRadius, float gravityAccel)
	{
		_lastWorldPosition = position;
		_lastWorldVelocity = velocity;
		_lastRadius = position.magnitude;
		_lastTotalSpeed = velocity.magnitude;
		_lastRadialVelocity = radialVelocity;
		Vector2 tangentRight = new Vector2(-radialUp.y, radialUp.x);
		_lastTangentialVelocity = Vector2.Dot(velocity, tangentRight);
		_lastPositionAngleDegrees = Mathf.Atan2(position.y, position.x) * Mathf.Rad2Deg;
		_lastVelocityAngleDegrees = _lastTotalSpeed > 0.0001f ? Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg : 0f;
		_returnFormulaAngleErrorRadians = _returnPhaseErrorDegrees * Mathf.Deg2Rad;
		_returnFormulaRadialDvEstimate = 0f;
		_returnFormulaRetrogradeDvEstimate = 0f;
		_returnFormulaCombinedDvEstimate = 0f;
		_orbitTelemetryValid = false;
		_orbitEccentricity = 0f;
		_orbitSpecificEnergy = 0f;
		_orbitSemiLatusRectum = 0f;
		_orbitApoapsisAltitude = 0f;
		_orbitPeriapsisAltitude = 0f;
		_orbitTrueAnomalyDegrees = 0f;
		if (_lastRadius <= 1f || planetRadius <= 1f || gravityAccel <= 0.0001f)
		{
			return;
		}
		// μ = g·r²；以当前重力反推局部二体引力参数，避免额外依赖未公开的质量字段。
		float mu = gravityAccel * _lastRadius * _lastRadius;
		float speedSquared = _lastTotalSpeed * _lastTotalSpeed;
		float radiusVelocity = Vector2.Dot(position, velocity);
		Vector2 eccentricityVector = ((speedSquared - mu / _lastRadius) * position - radiusVelocity * velocity) / mu;
		_orbitEccentricity = eccentricityVector.magnitude;
		_orbitSpecificEnergy = 0.5f * speedSquared - mu / _lastRadius;
		float specificAngularMomentum = _lastRadius * _lastTangentialVelocity;
		_orbitSemiLatusRectum = specificAngularMomentum * specificAngularMomentum / mu;
		if (_orbitEccentricity < 0.9999f && _orbitSemiLatusRectum > 0.001f)
		{
			float apoapsisRadius = _orbitSemiLatusRectum / Mathf.Max(1f - _orbitEccentricity, 0.0001f);
			float periapsisRadius = _orbitSemiLatusRectum / Mathf.Max(1f + _orbitEccentricity, 0.0001f);
			_orbitApoapsisAltitude = apoapsisRadius - planetRadius;
			_orbitPeriapsisAltitude = periapsisRadius - planetRadius;
			if (_orbitEccentricity > 0.0001f)
			{
				float cosTrueAnomaly = Mathf.Clamp(Vector2.Dot(eccentricityVector, position) / (_orbitEccentricity * _lastRadius), -1f, 1f);
				_orbitTrueAnomalyDegrees = Mathf.Acos(cosTrueAnomaly) * Mathf.Rad2Deg;
				if (_lastRadialVelocity < 0f)
				{
					_orbitTrueAnomalyDegrees = 360f - _orbitTrueAnomalyDegrees;
				}
			}
			float semiMajorAxis = -mu / (2f * Mathf.Min(_orbitSpecificEnergy, -0.0001f));
			float apoapsisSpeed = Mathf.Sqrt(Mathf.Max(mu * (2f / apoapsisRadius - 1f / semiMajorAxis), 0f));
			// 参考公式：Δv_r ≈ Δθ·v_apo·(1-e)/(1+e)。该值只用于实时公式遥测；实际落点仍由 Aero Trajectory 模拟闭环确认。
			_returnFormulaRadialDvEstimate = _returnFormulaAngleErrorRadians * apoapsisSpeed * (1f - _orbitEccentricity) / Mathf.Max(1f + _orbitEccentricity, 0.0001f);
			if (_orbitPeriapsisAltitude > 5000f)
			{
				float targetSemiMajorAxis = (_lastRadius + planetRadius) * 0.5f;
				float targetSpeed = Mathf.Sqrt(Mathf.Max(mu * (2f / _lastRadius - 1f / targetSemiMajorAxis), 0f));
				_returnFormulaRetrogradeDvEstimate = Mathf.Max(_lastTotalSpeed - targetSpeed, 0f);
			}
			_returnFormulaCombinedDvEstimate = Mathf.Sqrt(_returnFormulaRadialDvEstimate * _returnFormulaRadialDvEstimate + _returnFormulaRetrogradeDvEstimate * _returnFormulaRetrogradeDvEstimate);
			_orbitTelemetryValid = true;
		}
	}

	public void SetMode(int modeIndex)
	{
		if (_state == State.Idle)
		{
			_selectedMode = (LandingMode)modeIndex;
		}
	}

	public void SetModeDirect(LandingMode mode)
	{
		_selectedMode = mode;
	}

	private Vector2 GetNavigationTarget()
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			Location currentLocation = _worldLocation.Value;
			if ((Object)(object)currentLocation.planet != (Object)null)
			{
				try
				{
					Location launchPad = Base.planetLoader.spaceCenter.LaunchPadLocation;
					if (launchPad != null && (Object)(object)launchPad.planet == (Object)(object)currentLocation.planet)
					{
						return new Vector2((float)launchPad.position.x, (float)launchPad.position.y);
					}
				}
				catch (Exception ex)
				{
					Log("读取发射场坐标失败，使用地表基准点: " + ex.Message);
				}
				return new Vector2(0f, (float)currentLocation.planet.Radius);
			}
		}
		return new Vector2((float)settings.TargetX, (float)settings.TargetY);
	}

	private void HandleKeyboardInput()
	{
		if (Input.GetKeyDown((KeyCode)103))
		{
			ToggleLegs();
		}
	}

	private static Rocket GetPlayerRocket()
	{
		if ((Object)(object)GameManager.main == (Object)null)
		{
			return null;
		}
		foreach (Rocket rocket in GameManager.main.rockets)
		{
			if ((Object)(object)rocket != (Object)null && ((Obs<bool>)(object)((Player)rocket).isPlayer).Value)
			{
				return rocket;
			}
		}
		return null;
	}

	private bool RefreshReferences()
	{
		_rocket = GetPlayerRocket();
		if ((Object)(object)_rocket != (Object)null)
		{
			_worldLocation = ((Player)_rocket).location;
			_rb2d = _rocket.rb2d;
			if ((Object)(object)_worldLocation == (Object)null || (Object)(object)_rb2d == (Object)null || !_rb2d.simulated)
			{
				Deactivate();
				return false;
			}
			return true;
		}
		Deactivate();
		return false;
	}

	public void Activate()
	{
		_rocket = GetPlayerRocket();
		if ((Object)(object)_rocket == (Object)null)
		{
			Log("没有可用的玩家火箭");
			return;
		}
		_worldLocation = ((Player)_rocket).location;
		_rb2d = _rocket.rb2d;
		if ((Object)(object)((Obs<Planet>)(object)_worldLocation?.planet).Value == (Object)null)
		{
			Log("不在行星附近");
			return;
		}
		EngineModule[] modules = _rocket.partHolder.GetModules<EngineModule>();
		if (modules.Length == 0)
		{
			Log("火箭没有引擎，无法自动着陆");
			return;
		}
		Location value = _worldLocation.Value;
		Double2 value2 = ((Obs<Double2>)(object)_worldLocation.position).Value;
		Planet value3 = ((Obs<Planet>)(object)_worldLocation.planet).Value;
		Double2 gravity = value3.GetGravity(value2);
		double magnitude = gravity.magnitude;
		float num = (float)magnitude;
		float thrustAccel = GetThrustAccel();
		float num2 = thrustAccel / num;
		if (num2 < 1f)
		{
			Log("推力不足！TWR=" + num2.ToString("F2"));
			return;
		}
		int selectedModeIndex = Mathf.Clamp(ModSettings<HoverLanderSettingsData>.settings.SelectedMode, 0, ModeNames.Length - 1);
		// 兼容旧版保存的“自动选择”(索引 7)：首次启动后直接安全回退为默认模式。
		if (ModSettings<HoverLanderSettingsData>.settings.SelectedMode != selectedModeIndex)
		{
			ModSettings<HoverLanderSettingsData>.settings.SelectedMode = selectedModeIndex;
		}
		_selectedMode = (LandingMode)selectedModeIndex;
		_resolvedMode = _selectedMode;
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			string text = "";
			try
			{
				text = ((Object)value3).name ?? "";
			}
			catch
			{
			}
			if (!text.Equals("earth", StringComparison.OrdinalIgnoreCase) && !text.Equals("Earth", StringComparison.OrdinalIgnoreCase))
			{
				Log("返厂回收仅在地球可用！当前星球: " + text);
				return;
			}
			Vector2 val = default(Vector2);
			val = new Vector2(0f, (float)value3.Radius);
			Vector2 val2 = default(Vector2);
			val2 = new Vector2((float)value2.x, (float)value2.y);
			float num3 = Vector2.Angle(val2, val);
			if (num3 > 60f)
			{
				Log("距离发射点太远 (" + num3.ToString("F0") + "°)，取消返厂回收");
				return;
			}
		}
		_hoverStableTicks = 0;
		_legsDeployed = false;
		_initialMass = _rb2d.mass;
		SaveEngineStates();
		ActiveRockets.Add(_rocket);
		double terrainHeight = value.GetTerrainHeight(true);
		float sizeRadius = ((Player)_rocket).GetSizeRadius();
		float num4 = Mathf.Max((float)(terrainHeight - (double)sizeRadius), 0f);
		Vector2 val3 = default(Vector2);
		val3 = new Vector2((float)value2.x, (float)value2.y);
		Vector2 normalized = val3.normalized;
		Vector2 val4 = default(Vector2);
		val4 = new Vector2((float)((Obs<Double2>)(object)_worldLocation.velocity).Value.x, (float)((Obs<Double2>)(object)_worldLocation.velocity).Value.y);
		float num5 = Vector2.Dot(val4, normalized);
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			InitializeReturnToLaunch(num4, num5);
		}
		else if (num4 > 500f && num5 > 0f)
		{
			_state = State.WaitingDescent;
			Log("等待过最高点 | 高度=" + num4.ToString("F0") + "m 上升中");
		}
		else if (num4 < 30f)
		{
			_state = State.Burning;
			IgniteEngines();
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
			Log("低高度直接点火 | TWR=" + num2.ToString("F2") + " | 高度=" + num4.ToString("F0") + "m");
		}
		else
		{
			_state = State.Orienting;
			Log("自动驾驶已激活 | TWR=" + num2.ToString("F2") + " | 高度=" + num4.ToString("F0") + "m | 模式=" + ModeNames[(int)_resolvedMode]);
		}
	}

	public void Deactivate()
	{
		if (_state == State.Idle)
		{
			return;
		}
		_state = State.Idle;
		_returnTargetArmed = false;
		_returnUsingFormulaGuidance = false;
		_formulaBurnTicks = 0;
		_formulaBurnDurationTicks = 0;
		_formulaBurnDeltaV = 0f;
		_formulaBurnDirection = Vector2.zero;
		_formulaTrueAnomalyDegrees = 0f;
		_formulaLandingErrorDegrees = 0f;
		_formulaRadialDeltaV = 0f;
		_formulaRetrogradeDeltaV = 0f;
		_returnRaiseTicks = 0;
		_returnCorrectionTicks = 0;
		_returnAlignmentTicks = 0;
		_returnCorrectionPasses = 0;
		_returnAeroImpactStableSamples = 0;
		_returnTouchdownStableTicks = 0;
		_landingTouchdownStableTicks = 0;
		_highSpeedBrakeActive = false;
		_returnAeroImpact = Vector2.zero;
		_returnAeroImpactValid = false;
		_returnAeroTrajectoryDetected = false;
		_returnAeroImpactRefreshTime = 0f;
		_returnDiagnosticMessage = "返厂诊断未启动";
		_returnAeroImpactDistanceMeters = 0f;
		_returnSawAscent = false;
		_returnPhaseErrorDegrees = 0f;
		_returnCorrectionUp = Vector2.zero;
		_returnApexPeakAltitude = 0f;
		_returnApexDeclineTicks = 0;
		_returnApexWatchActive = false;
		_returnTargetApoapsisAltitude = 0.0;
		_hoverStableTicks = 0;
		try
		{
			RestoreEngineStates();
		}
		catch (Exception ex)
		{
			Log("恢复引擎状态失败: " + ex.Message);
		}
		try
		{
			if ((Object)(object)_rocket != (Object)null)
			{
				((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
				ActiveRockets.Remove(_rocket);
			}
		}
		catch (Exception ex2)
		{
			Log("关闭油门失败: " + ex2.Message);
		}
		Log("自动驾驶已停用");
	}

	public void StartLanding()
	{
		if (_state == State.Hovering)
		{
			_state = State.Landing;
				Log("最终下降开始");
		}
	}

	public void ReturnToHover()
	{
		if (_state == State.Landing)
		{
			_state = State.Hovering;
				Log("返回悬停");
		}
	}

	public void ToggleLegs()
	{
		if ((Object)(object)_rocket == (Object)null)
		{
			_rocket = GetPlayerRocket();
		}
		if (!((Object)(object)_rocket == (Object)null))
		{
			_legsDeployed = !_legsDeployed;
			DeployLegsInternal(_legsDeployed);
			Log("着陆腿: " + (_legsDeployed ? "已展开" : "已收起"));
		}
	}

	private void CheckDeployLegs(float altitude)
	{
		if (!_legsDeployed && !((Object)(object)_rocket == (Object)null))
		{
			HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
			if (settings.DeployLegsOnLanding && !(altitude > settings.DeployLegsAtAltitude))
			{
				_legsDeployed = true;
				DeployLegsInternal(deploy: true);
				Log("自动展开着陆腿 | 高度=" + altitude.ToString("F0") + "m");
			}
		}
	}

	private void DeployLegsInternal(bool deploy)
	{
		if ((Object)(object)_rocket == (Object)null)
		{
			return;
		}
		Part[] array = _rocket.partHolder.GetArray();
		Part[] array2 = array;
		foreach (Part val in array2)
		{
			string name = ((Object)((Component)val).gameObject).name;
			if (!(name == "Landing Leg") && !(name == "Landing Leg Big") && !name.Contains("Landing Leg"))
			{
				continue;
			}
			MoveModule val2 = val.GetModules<MoveModule>().FirstOrDefault();
			if ((Object)(object)val2 != (Object)null)
			{
				if (deploy)
				{
					val2.Activate();
				}
				else
				{
					val2.SetTargetTime(0f);
				}
			}
		}
	}

	private void SaveEngineStates()
	{
		if (!((Object)(object)_rocket == (Object)null))
		{
			EngineModule[] modules = _rocket.partHolder.GetModules<EngineModule>();
			_engineStates = modules.Select((EngineModule e) => ((ReferenceVariable<bool>)(object)e.engineOn).Value).ToArray();
		}
	}

	private void RestoreEngineStates()
	{
		if (_engineStates != null && !((Object)(object)_rocket == (Object)null))
		{
			EngineModule[] modules = _rocket.partHolder.GetModules<EngineModule>();
			for (int i = 0; i < Mathf.Min(modules.Length, _engineStates.Length); i++)
			{
				((ReferenceVariable<bool>)(object)modules[i].engineOn).Value = _engineStates[i];
			}
			_engineStates = null;
		}
	}

	private void IgniteEngines()
	{
		if ((Object)(object)_rocket == (Object)null)
		{
			return;
		}
		EngineModule[] modules = _rocket.partHolder.GetModules<EngineModule>();
		if (modules.Length == 0)
		{
			return;
		}
		if (_engineStates != null && _engineStates.Length == modules.Length)
		{
			for (int i = 0; i < modules.Length; i++)
			{
				if (_engineStates[i])
				{
					((ReferenceVariable<bool>)(object)modules[i].engineOn).Value = true;
				}
			}
		}
		else
		{
			EngineModule[] array = modules;
			foreach (EngineModule val in array)
			{
				((ReferenceVariable<bool>)(object)val.engineOn).Value = true;
			}
		}
	}

	private bool RuntimeLoggingEnabled => ModSettings<HoverLanderSettingsData>.settings.EnableRuntimeLog;

	private void Log(string msg)
	{
		if (RuntimeLoggingEnabled)
		{
			Debug.Log((object)("[Auto-landing Flight Suite] " + msg));
		}
	}

	private void TraceReturnDiagnostic(string message)
	{
		// 高级参数窗口始终保留可读诊断；仅控制台输出受“运行日志”开关控制。
		_returnDiagnosticMessage = message;
		if (RuntimeLoggingEnabled && (string.IsNullOrEmpty(_lastReturnDiagnosticLog) || UnityEngine.Time.realtimeSinceStartup >= _nextReturnDiagnosticLogTime))
		{
			Debug.Log((object)("[Auto-landing Flight Suite][ReturnDiag] " + message));
			_lastReturnDiagnosticLog = message;
			_nextReturnDiagnosticLogTime = UnityEngine.Time.realtimeSinceStartup + 1f;
		}
	}

	private float GetThrustAccel()
	{
		if ((Object)(object)_rb2d == (Object)null || _rb2d.mass <= 0f || (Object)(object)_rocket == (Object)null)
		{
			return 0f;
		}
		float num = _rocket.partHolder.GetModules<EngineModule>().Sum((EngineModule e) => ((Composed<float>)(object)e.thrust).Value * 9.8f);
		return num / _rb2d.mass;
	}

	private Vector2 GetLaunchPadTangentDirection(Vector2 radialUp)
	{
		Double2 rawPosition = ((Obs<Double2>)(object)_worldLocation.position).Value;
		Vector2 currentPosition = new Vector2((float)rawPosition.x, (float)rawPosition.y);
		Vector2 targetOffset = GetNavigationTarget() - currentPosition;
		Vector2 tangentToLaunchPad = targetOffset - Vector2.Dot(targetOffset, radialUp) * radialUp;
		if (tangentToLaunchPad.sqrMagnitude <= 0.01f)
		{
			return Vector2.zero;
		}
		// 切向分量负责把地表落点推向发射场；向外前置角延长滞空时间并让近拱点抬升，
		// 使较大范围的返厂修正有足够时间生效。
		float strength = Mathf.Clamp01(Mathf.Abs(_returnPhaseErrorDegrees) / 60f);
		float leadDegrees = Mathf.Lerp(ReturnGuidanceBaseLeadDegrees, ReturnGuidanceMaxLeadDegrees, strength);
		float leadRadians = leadDegrees * ((float)Math.PI / 180f);
		Vector2 direction = tangentToLaunchPad.normalized * Mathf.Cos(leadRadians) + radialUp * Mathf.Sin(leadRadians);
		return direction.normalized;
	}

	private Vector2 ComputeDesiredUp(Vector2 horizontalVel, float horizontalSpeed, Vector2 radialUp, Double2 velocity)
	{
		if (_returnUsingFormulaGuidance && (_state == State.ReturnRaiseOrienting || _state == State.ReturnRaising || _state == State.ReturnTargetOrienting || _state == State.ReturnTargetCorrecting) && _formulaBurnDirection.sqrMagnitude > 0.01f)
		{
			return _formulaBurnDirection;
		}
		if (_state == State.ReturnCoastingToApex)
		{
			// 滑行阶段冻结当前姿态并消除角速度，避免每帧跟随速度向量导致乱转。
			return new Vector2(((Component)_rb2d).transform.up.x, ((Component)_rb2d).transform.up.y);
		}
		if (_state == State.ReturnTargetOrienting || _state == State.ReturnTargetCorrecting)
		{
			// 主方向始终锁定为“发射场切向分量 + 向外前置角”，避免侧向减速抢走回收所需的落点修正能力。
			Vector2 impactCorrectionUp = _returnCorrectionUp.sqrMagnitude > 0.01f ? _returnCorrectionUp : GetLaunchPadTangentDirection(radialUp);
			if (_state == State.ReturnTargetCorrecting && horizontalSpeed > ReturnFinalLateralSafeSpeed && impactCorrectionUp.sqrMagnitude > 0.01f)
			{
				// 只在预测落点已进入发射场附近（2.1 km 内）时，叠加小比例逆速度分量；远距离时完全优先纠正落点。
				float nearTarget = Mathf.Clamp01((ReturnTargetImpactDistanceMeters * 3f - _returnAeroImpactDistanceMeters) / (ReturnTargetImpactDistanceMeters * 2f));
				float brakeWeight = ReturnCorrectionLateralBrakeMaxWeight * nearTarget;
				Vector2 lateralBrake = -horizontalVel / horizontalSpeed;
				return (impactCorrectionUp * (1f - brakeWeight) + lateralBrake * brakeWeight).normalized;
			}
			return impactCorrectionUp;
		}
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		if ((_state == State.Burning || _state == State.Landing) && _resolvedMode == LandingMode.ReturnToLaunch && !_returnTargetArmed)
		{
			// 最终下降继续按 Aero Trajectory 偏差保留一部分落点校正；侧向刹车与落点收敛并行，而非二选一。
			Vector2 finalDescentUp = radialUp;
			if (horizontalSpeed > ReturnFinalLateralSafeSpeed)
			{
					// 返厂落点已锁定后，水平速度必须尽早清零；按速度增大倾角，最高 32°。
					float tiltDegrees = Mathf.Clamp(horizontalSpeed * 2f, 8f, ReturnFinalLateralMaxTiltDegrees);
				float tiltRadians = tiltDegrees * Mathf.Deg2Rad;
				Vector2 lateralBrake = -horizontalVel / horizontalSpeed;
				finalDescentUp = (radialUp * Mathf.Cos(tiltRadians) + lateralBrake * Mathf.Sin(tiltRadians)).normalized;
			}
			if (_returnAeroImpactValid && _returnAeroImpactDistanceMeters > ReturnFinalImpactCorrectionSoftBandMeters)
			{
				Vector2 impactCorrectionUp = GetLaunchPadTangentDirection(radialUp);
				if (impactCorrectionUp.sqrMagnitude > 0.01f)
				{
						float correctionWeight = ReturnFinalImpactCorrectionMaxWeight * Mathf.Clamp01((_returnAeroImpactDistanceMeters - ReturnFinalImpactCorrectionSoftBandMeters) / (ReturnTargetImpactDistanceMeters - ReturnFinalImpactCorrectionSoftBandMeters));
						// 水平速度偏大时先清除惯性，避免落点保护继续抢走侧向制动能力。
						float lateralUrgency = Mathf.Clamp01((horizontalSpeed - ReturnFinalLateralSafeSpeed) / 5f);
						correctionWeight *= 1f - lateralUrgency * 0.7f;
						finalDescentUp = (finalDescentUp * (1f - correctionWeight) + impactCorrectionUp * correctionWeight).normalized;
				}
			}
			return finalDescentUp;
		}
		if (_state == State.Burning || _state == State.Hovering || _state == State.Landing)
		{
			Vector2 val4;
			if ((_resolvedMode == LandingMode.ReturnToLaunch && _returnTargetArmed) || settings.UseTarget)
			{
				Vector2 navigationTarget = GetNavigationTarget();
				Double2 value = ((Obs<Double2>)(object)_worldLocation.position).Value;
				Vector2 val = default(Vector2);
				val = new Vector2((float)value.x, (float)value.y);
				Vector2 val2 = navigationTarget - val;
				float magnitude = val2.magnitude;
				if (magnitude > 5f)
				{
					Vector2 val3 = val2 - Vector2.Dot(val2, radialUp) * radialUp;
					float magnitude2 = val3.magnitude;
					if (magnitude2 > 0.1f)
					{
						float num = ((_resolvedMode == LandingMode.ReturnToLaunch) ? 30f : settings.MaxNavTilt);
						float num2 = Mathf.Min(magnitude * settings.NavGain * 0.5f, num);
						float num3 = num2 * ((float)Math.PI / 180f);
						val4 = radialUp * Mathf.Cos(num3) + val3.normalized * Mathf.Sin(num3);
						return val4.normalized;
					}
				}
			}
			if (horizontalSpeed > 0.1f)
			{
				float num4 = Mathf.Min(horizontalSpeed * 1.5f, 10f);
				float num5 = num4 * ((float)Math.PI / 180f);
				Vector2 val5 = -horizontalVel / horizontalSpeed;
				val4 = radialUp * Mathf.Cos(num5) + val5 * Mathf.Sin(num5);
				return val4.normalized;
			}
			return radialUp;
		}
		Vector2 val6 = default(Vector2);
		val6 = new Vector2((float)velocity.x, (float)velocity.y);
		return (val6.magnitude > 0.5f) ? (-val6.normalized) : new Vector2(((Component)_rb2d).transform.up.x, ((Component)_rb2d).transform.up.y);
	}

	private void InitializeReturnToLaunch(float altitude, float radialVelocity)
	{
		_returnTargetArmed = false;
		_returnUsingFormulaGuidance = ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm == 1;
		_formulaBurnTicks = 0;
		_formulaBurnDurationTicks = 0;
		_formulaBurnDeltaV = 0f;
		_formulaBurnDirection = Vector2.zero;
		_formulaTrueAnomalyDegrees = 0f;
		_formulaLandingErrorDegrees = 0f;
		_formulaRadialDeltaV = 0f;
		_formulaRetrogradeDeltaV = 0f;
		_returnRaiseTicks = 0;
		_returnCorrectionTicks = 0;
		_returnAlignmentTicks = 0;
		_returnCorrectionPasses = 0;
		_returnAeroImpactStableSamples = 0;
		_returnTouchdownStableTicks = 0;
		_landingTouchdownStableTicks = 0;
		_highSpeedBrakeActive = false;
		_returnAeroImpact = Vector2.zero;
		_returnAeroImpactValid = false;
		_returnAeroTrajectoryDetected = false;
		_returnAeroImpactRefreshTime = 0f;
		_returnDiagnosticMessage = "返厂诊断未启动";
		_returnAeroImpactDistanceMeters = 0f;
		_returnSawAscent = false;
		// 不用单帧径向速度判断当前位置。无论当前在半拱点前、附近或已经过点，
		// 都从当前高度开始观察，确认高度峰值后立即开始落点修正。
		BeginReturnApexWatch(altitude);
		_state = State.WaitingDescent;
		Log(_returnUsingFormulaGuidance ? "返厂回收：已启用公式半拱点算法，正在判定三段轨道状态" : "返厂回收：正在确认半拱点，确认后立即调整发射场落点");
	}

	private void ArmReturnTarget(string reason)
	{
		_returnTargetArmed = true;
		Vector2 target = GetNavigationTarget();
		Log(reason + " | 发射场=(" + target.x.ToString("F0") + ", " + target.y.ToString("F0") + ")");
	}

	private void BeginReturnApexWatch(float altitude)
	{
		_returnApexPeakAltitude = altitude;
		_returnApexDeclineTicks = 0;
		_returnApexWatchActive = true;
	}

	private bool HasPassedReturnApex(float altitude)
	{
		if (!_returnApexWatchActive)
		{
			BeginReturnApexWatch(altitude);
			return false;
		}
		if (altitude > _returnApexPeakAltitude)
		{
			_returnApexPeakAltitude = altitude;
			_returnApexDeclineTicks = 0;
			return false;
		}
		if (altitude < _returnApexPeakAltitude - ReturnApexDropThreshold)
		{
			_returnApexDeclineTicks++;
			if (_returnApexDeclineTicks >= ReturnApexConfirmTicks)
			{
				_returnApexWatchActive = false;
				return true;
			}
		}
		else
		{
			_returnApexDeclineTicks = 0;
		}
		return false;
	}

	private bool TryGetCurrentOrbit(out Orbit orbit)
	{
		orbit = null;
		if (_worldLocation == null)
		{
			return false;
		}
		bool success;
		orbit = Orbit.TryCreateOrbit(_worldLocation.Value, calculateTimeParameters: true, calculateEncounters: false, out success);
		return success && orbit != null && orbit.period > 0.0 && !double.IsNaN(orbit.apoapsis);
	}

	private bool TryGetFormulaOrbit(out Orbit orbit, out Location current, out float trueAnomalyDegrees)
	{
		orbit = null;
		current = null;
		trueAnomalyDegrees = 0f;
		if (!TryGetCurrentOrbit(out orbit) || _worldLocation == null)
		{
			return false;
		}
		current = _worldLocation.Value;
		trueAnomalyDegrees = Mathf.Repeat((float)(orbit.GetTrueAnomaly(WorldTime.main.worldTime) * (180.0 / Math.PI)), 360f);
		_formulaTrueAnomalyDegrees = trueAnomalyDegrees;
		return true;
	}

	private void SetFormulaThrottleOff()
	{
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
		_lastThrottle = 0f;
	}

	private void FallBackFormulaReturnToAero(string reason)
	{
		// 公式需要有效的二体轨道与可计算的参数；瞬时不可用时绝不取消返厂，而是无缝回退到已验证的 Aero 闭环。
		_returnUsingFormulaGuidance = false;
		_formulaBurnDirection = Vector2.zero;
		_formulaBurnTicks = 0;
		_formulaBurnDurationTicks = 0;
		_returnAeroImpactValid = false;
		BeginReturnApexWatch(_lastAltitude);
		_state = State.WaitingDescent;
		TraceReturnDiagnostic("公式返厂暂不可用，已切换 Aero Trajectory 回退：" + reason);
	}

	private void HandleFormulaReturnWaiting()
	{
		SetFormulaThrottleOff();
		if (!TryGetFormulaOrbit(out Orbit orbit, out Location current, out float trueAnomalyDegrees))
		{
			FallBackFormulaReturnToAero("当前速度或轨道参数不足");
			return;
		}
		float apexDelta = Mathf.Abs(Mathf.DeltaAngle(trueAnomalyDegrees, 180f));
		if (apexDelta <= FormulaApexWindowDegrees)
		{
			_state = State.ReturnTargetOrienting;
			TraceReturnDiagnostic("公式返厂：位于半拱点窗口，准备执行径向/逆向合成修正");
			return;
		}
		if (trueAnomalyDegrees < 180f - FormulaApexWindowDegrees)
		{
			_state = State.ReturnCoastingToApex;
			TraceReturnDiagnostic("公式返厂：未过半拱点，关机滑行至半拱点");
			return;
		}
		// 已过半拱点：若近拱点会进入地表，先按参考公式顺向加速抬升近拱点；否则等待下一次半拱点。
		float periapsisAltitude = (float)(orbit.periapsis - current.planet.Radius);
		if (periapsisAltitude < FormulaPeriapsisSafetyMargin)
		{
			PrepareFormulaPeriapsisRaise(current);
			return;
		}
		_state = State.ReturnCoastingToApex;
		TraceReturnDiagnostic("公式返厂：已过半拱点但近拱点安全，等待下一次半拱点");
	}

	private void PrepareFormulaPeriapsisRaise(Location current)
	{
		double safePeriapsisRadius = current.planet.Radius + FormulaSafePeriapsisAltitude;
		double targetSemiMajorAxis = (current.Radius + safePeriapsisRadius) * 0.5;
		double targetSpeed = Math.Sqrt(Math.Max(current.planet.mass * (2.0 / current.Radius - 1.0 / targetSemiMajorAxis), 0.0));
		float deltaV = Mathf.Clamp((float)(targetSpeed - current.velocity.magnitude), 0f, FormulaMaximumDeltaVPerBurn);
		if (deltaV < FormulaMinimumDeltaV)
		{
			_state = State.ReturnCoastingToApex;
			TraceReturnDiagnostic("公式返厂：顺向抬升 Δv 很小，直接等待新半拱点");
			return;
		}
		Vector2 prograde = new Vector2((float)current.velocity.x, (float)current.velocity.y).normalized;
		ScheduleFormulaBurn(prograde, deltaV, State.ReturnRaiseOrienting, "公式返厂：已过半拱点，顺向抬升近拱点");
	}

	private bool TryCalculateFormulaCorrection(out Vector2 burnDirection, out float totalDeltaV)
	{
		burnDirection = Vector2.zero;
		totalDeltaV = 0f;
		if (!TryGetFormulaOrbit(out Orbit orbit, out Location current, out float trueAnomalyDegrees))
		{
			return false;
		}
		if (orbit.ecc <= 0.000001 || orbit.ecc >= 0.9999)
		{
			return false;
		}
		float surfaceRatio = (float)((orbit.slr / current.planet.Radius - 1.0) / orbit.ecc);
		// 轨道尚未穿过地表时没有实数交点。此时以近拱点方向作为落点误差的连续近似，
		// 并由下方的逆向 Δv 自动把近拱点压入地表；不能因此直接取消返厂。
		bool hasSurfaceIntersection = surfaceRatio >= -1f && surfaceRatio <= 1f;
		float surfaceTrueAnomaly = hasSurfaceIntersection ? Mathf.Acos(Mathf.Clamp(surfaceRatio, -1f, 1f)) : 0f;
		float landingAngleDegrees = hasSurfaceIntersection
			? Mathf.Repeat((float)((orbit.arg + surfaceTrueAnomaly * orbit.direction) * (180.0 / Math.PI)), 360f)
			: Mathf.Repeat((float)(orbit.arg * (180.0 / Math.PI)), 360f);
		Vector2 target = GetNavigationTarget();
		float targetAngleDegrees = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
		float errorDegrees = Mathf.DeltaAngle(landingAngleDegrees, targetAngleDegrees);
		_formulaLandingErrorDegrees = errorDegrees;
		_returnPhaseErrorDegrees = errorDegrees;
		_returnAeroImpactDistanceMeters = Mathf.Abs(errorDegrees) * Mathf.Deg2Rad * (float)current.planet.Radius;
		double currentTime = WorldTime.main.worldTime;
		double apoapsisTime = orbit.GetNextTrueAnomalyPassTime(currentTime, Math.PI);
		Location apoapsisLocation = orbit.GetLocation(apoapsisTime);
		Vector2 velocityDirection = new Vector2((float)apoapsisLocation.velocity.x, (float)apoapsisLocation.velocity.y).normalized;
		float apoapsisSpeed = velocityDirection.sqrMagnitude > 0.001f ? (float)apoapsisLocation.velocity.magnitude : 0f;
		float errorRadians = errorDegrees * Mathf.Deg2Rad;
		_formulaRadialDeltaV = errorRadians * apoapsisSpeed * (float)((1.0 - orbit.ecc) / (1.0 + orbit.ecc));
		_formulaRetrogradeDeltaV = 0f;
		if (!hasSurfaceIntersection || orbit.periapsis > current.planet.Radius + FormulaPeriapsisBurnAltitude)
		{
			double targetSemiMajorAxis = (apoapsisLocation.Radius + current.planet.Radius) * 0.5;
			double targetApoapsisSpeed = Math.Sqrt(Math.Max(current.planet.mass * (2.0 / apoapsisLocation.Radius - 1.0 / targetSemiMajorAxis), 0.0));
			_formulaRetrogradeDeltaV = Mathf.Max(apoapsisSpeed - (float)targetApoapsisSpeed, 0f);
		}
		Vector2 radialDirection = new Vector2(-velocityDirection.y, velocityDirection.x) * Mathf.Sign(_formulaRadialDeltaV == 0f ? errorDegrees : _formulaRadialDeltaV);
		Vector2 retrogradeDirection = -velocityDirection;
		burnDirection = (radialDirection * Mathf.Abs(_formulaRadialDeltaV) + retrogradeDirection * _formulaRetrogradeDeltaV).normalized;
		totalDeltaV = Mathf.Clamp(Mathf.Sqrt(_formulaRadialDeltaV * _formulaRadialDeltaV + _formulaRetrogradeDeltaV * _formulaRetrogradeDeltaV), 0f, FormulaMaximumDeltaVPerBurn);
		return burnDirection.sqrMagnitude > 0.001f;
	}

	private void ScheduleFormulaBurn(Vector2 direction, float deltaV, State orientState, string diagnostic)
	{
		_formulaBurnDirection = direction.normalized;
		_formulaBurnDeltaV = Mathf.Clamp(deltaV, 0f, FormulaMaximumDeltaVPerBurn);
		float thrustAccel = Mathf.Max(GetThrustAccel(), 0.1f);
		_formulaBurnDurationTicks = Mathf.Clamp(Mathf.CeilToInt(_formulaBurnDeltaV / thrustAccel / Mathf.Max(Time.fixedDeltaTime, 0.01f)), 1, 600);
		_formulaBurnTicks = 0;
		_state = orientState;
		TraceReturnDiagnostic(diagnostic + " | Δv=" + _formulaBurnDeltaV.ToString("F3") + "m/s，脉冲=" + _formulaBurnDurationTicks + " 帧");
	}

	private void HandleFormulaCoastingToApex()
	{
		SetFormulaThrottleOff();
		if (!TryGetFormulaOrbit(out Orbit orbit, out Location current, out float trueAnomalyDegrees))
		{
			FallBackFormulaReturnToAero("滑行期间轨道暂不可用");
			return;
		}
		if (Mathf.Abs(Mathf.DeltaAngle(trueAnomalyDegrees, 180f)) <= FormulaApexWindowDegrees)
		{
			_state = State.ReturnTargetOrienting;
			TraceReturnDiagnostic("公式返厂：到达半拱点窗口，计算落点角误差");
		}
	}

	private void HandleFormulaRaiseOrienting(bool oriented)
	{
		SetFormulaThrottleOff();
		if (oriented)
		{
			_formulaBurnTicks = 0;
			_state = State.ReturnRaising;
			IgniteEngines();
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		}
	}

	private void HandleFormulaRaising()
	{
		_formulaBurnTicks++;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		_lastThrottle = 1f;
		((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 1f;
		if (_formulaBurnTicks >= _formulaBurnDurationTicks)
		{
			SetFormulaThrottleOff();
			_formulaBurnDirection = Vector2.zero;
			BeginReturnApexWatch(_lastAltitude);
			_state = State.ReturnCoastingToApex;
			TraceReturnDiagnostic("公式返厂：顺向抬升脉冲结束，等待新半拱点");
		}
	}

	private void HandleFormulaTargetOrienting(bool oriented)
	{
		SetFormulaThrottleOff();
		if (!TryCalculateFormulaCorrection(out Vector2 direction, out float totalDeltaV))
		{
			FallBackFormulaReturnToAero("无法形成稳定的公式合成 Δv");
			return;
		}
		if (_returnAeroImpactDistanceMeters <= ReturnTargetImpactDistanceMeters || _returnCorrectionPasses >= FormulaMaximumCorrectionPasses || totalDeltaV < FormulaMinimumDeltaV)
		{
			_returnTargetArmed = false;
			_formulaBurnDirection = Vector2.zero;
			IgniteEngines();
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
			_state = State.Burning;
			TraceReturnDiagnostic("公式返厂：落点角误差已收敛，切换默认直接着陆");
			return;
		}
		_formulaBurnDirection = direction;
		if (!oriented)
		{
			return;
		}
		ScheduleFormulaBurn(direction, totalDeltaV, State.ReturnTargetCorrecting, "公式返厂：半拱点执行径向 + 逆向合成修正");
		IgniteEngines();
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
	}

	private void HandleFormulaTargetCorrecting()
	{
		_formulaBurnTicks++;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		_lastThrottle = 1f;
		((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 1f;
		if (_formulaBurnTicks >= _formulaBurnDurationTicks)
		{
			SetFormulaThrottleOff();
			_formulaBurnDirection = Vector2.zero;
			_returnCorrectionPasses++;
			_state = State.ReturnTargetOrienting;
			TraceReturnDiagnostic("公式返厂：合成修正脉冲结束，复核新的表面落点角误差");
		}
	}

	private bool TryUpdateReturnPhaseError(out float periapsisAltitude)
	{
		periapsisAltitude = 0f;
		if (!TryGetCurrentOrbit(out Orbit orbit) || _worldLocation == null)
		{
			return false;
		}
		Location current = _worldLocation.Value;
		periapsisAltitude = (float)(orbit.periapsis - current.planet.Radius);
		// 优先使用 Aero Trajectory 正在绘制的 Verlet 空气阻力轨迹；这样返厂判定与黄色轨迹一致。
		// 积分器开销较大，姿态对齐阶段最多每 0.25 秒刷新一次；每个修正脉冲结束时会主动清空缓存。
		if (!_returnAeroImpactValid || UnityEngine.Time.realtimeSinceStartup >= _returnAeroImpactRefreshTime)
		{
			if (!TryGetAeroTrajectoryImpact(out _returnAeroImpact))
			{
				TraceReturnDiagnostic("Aero Trajectory 未给出有效空气阻力落点");
				return false;
			}
			_returnAeroImpactValid = true;
			_returnAeroImpactRefreshTime = UnityEngine.Time.realtimeSinceStartup + ReturnAeroImpactRefreshSeconds;
		}
		Vector2 predictedImpact = _returnAeroImpact;
		Vector2 target = GetNavigationTarget();
		float targetAngle = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
		float predictedImpactAngle = Mathf.Atan2(predictedImpact.y, predictedImpact.x) * Mathf.Rad2Deg;
		_returnPhaseErrorDegrees = Mathf.DeltaAngle(predictedImpactAngle, targetAngle);
		_returnAeroImpactDistanceMeters = Mathf.Abs(_returnPhaseErrorDegrees) * Mathf.Deg2Rad * (float)current.planet.Radius;
		TraceReturnDiagnostic("Aero 落点偏差=" + _returnAeroImpactDistanceMeters.ToString("F0") + "m，角度=" + _returnPhaseErrorDegrees.ToString("F3") + "°");
		return true;
	}

	private bool TryGetAeroTrajectoryImpact(out Vector2 impact)
	{
		impact = Vector2.zero;
		try
		{
			Assembly aeroAssembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault((Assembly assembly) => assembly.GetName().Name == "AeroTrajectory");
			if (aeroAssembly == null)
			{
				_returnAeroTrajectoryDetected = false;
				TraceReturnDiagnostic("未检测到 AeroTrajectory.dll");
				return false;
			}
			_returnAeroTrajectoryDetected = true;
			Type managerType = aeroAssembly.GetType("AeroTrajectory.TrajectoryManager");
			Type simulationType = aeroAssembly.GetType("AeroTrajectory.TrajectorySimulation");
			if (managerType == null || simulationType == null)
			{
				return false;
			}
			MethodInfo canRunSimulation = managerType.GetMethod("CanRunSimulation", BindingFlags.Static | BindingFlags.NonPublic);
			ConstructorInfo constructor = simulationType.GetConstructor(new Type[3]
			{
				typeof(Rocket),
				typeof(Location),
				typeof(float)
			});
			MethodInfo stepMethod = simulationType.GetMethod("Step", BindingFlags.Instance | BindingFlags.Public);
			if (canRunSimulation == null || constructor == null || stepMethod == null)
			{
				return false;
			}
			object[] startArgs = new object[2];
			if (!(bool)canRunSimulation.Invoke(null, startArgs) || !(startArgs[0] is Rocket rocket) || !(startArgs[1] is Location startLocation))
			{
				return false;
			}
			object settingsData = GetAeroTrajectorySettings(aeroAssembly);
			List<float> simulationAngles = GetAeroTrajectoryAngles(aeroAssembly, simulationType, rocket, settingsData, GetNavigationTarget());
			int iterations = GetAeroTrajectoryIterations(settingsData);
			Vector2 target = GetNavigationTarget();
			float bestError = float.MaxValue;
			bool foundImpact = false;
			foreach (float angle in simulationAngles)
			{
				if (TryRunAeroTrajectorySimulation(constructor, stepMethod, rocket, startLocation, angle, iterations, out Vector2 candidateImpact))
				{
					float candidateAngle = Mathf.Atan2(candidateImpact.y, candidateImpact.x) * Mathf.Rad2Deg;
					float targetAngle = Mathf.Atan2(target.y, target.x) * Mathf.Rad2Deg;
					float error = Mathf.Abs(Mathf.DeltaAngle(candidateAngle, targetAngle));
					if (!foundImpact || error < bestError)
					{
						impact = candidateImpact;
						bestError = error;
						foundImpact = true;
					}
				}
			}
			return foundImpact;
		}
		catch (Exception ex)
		{
			TraceReturnDiagnostic("Aero Trajectory 预测异常: " + ex.Message);
			return false;
		}
	}

	private static object GetAeroTrajectorySettings(Assembly aeroAssembly)
	{
		Type settingsType = aeroAssembly.GetType("AeroTrajectory.Settings");
		PropertyInfo propertyInfo = settingsType?.GetProperty("settings", BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy);
		if (propertyInfo != null)
		{
			return propertyInfo.GetValue(null);
		}
		FieldInfo fieldInfo = settingsType?.GetField("settings", BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy);
		return fieldInfo?.GetValue(null);
	}

	private static int GetAeroTrajectoryIterations(object settingsData)
	{
		object value = settingsData?.GetType().GetField("simulationIterations")?.GetValue(settingsData);
		return value is int num ? Mathf.Clamp(num, 1, ReturnAeroImpactDefaultIterations) : ReturnAeroImpactDefaultIterations;
	}

	private static List<float> GetAeroTrajectoryAngles(Assembly aeroAssembly, Type simulationType, Rocket rocket, object settingsData, Vector2 target)
	{
		string text = settingsData?.GetType().GetField("simulationType")?.GetValue(settingsData)?.ToString() ?? "CurrentAngle";
		if (text == "Prograde")
		{
			return new List<float> { Mathf.Deg2Rad * rocket.GetRotation() - Mathf.PI / 2f };
		}
		if (text == "Retrograde")
		{
			return new List<float> { Mathf.Deg2Rad * rocket.GetRotation() + Mathf.PI / 2f };
		}
		if (text == "MinMaxRange")
		{
			MethodInfo surfacesMethod = simulationType.GetMethod("GetExposedSurfaces", BindingFlags.Static | BindingFlags.Public);
			MethodInfo dragMethod = simulationType.GetMethod("GetDragCoefficent", BindingFlags.Static | BindingFlags.Public);
			if (surfacesMethod != null && dragMethod != null)
			{
				float angleMin = 0f;
				float angleMax = 0f;
				float dragMin = float.PositiveInfinity;
				float dragMax = float.NegativeInfinity;
				for (int i = 0; i < 100; i++)
				{
					float angle = Mathf.PI * (float)i / 50f;
					object surfaces = surfacesMethod.Invoke(null, new object[2] { rocket, angle });
					float drag = (float)dragMethod.Invoke(null, new object[1] { surfaces });
					if (drag < dragMin)
					{
						dragMin = drag;
						angleMin = angle;
					}
					else if (drag > dragMax)
					{
						dragMax = drag;
						angleMax = angle;
					}
				}
				return new List<float> { angleMin, angleMax };
			}
		}
		return new List<float> { (float)rocket.location.velocity.Value.AngleRadians - Mathf.PI / 2f };
	}

	private static bool TryRunAeroTrajectorySimulation(ConstructorInfo constructor, MethodInfo stepMethod, Rocket rocket, Location startLocation, float angle, int iterations, out Vector2 impact)
	{
		impact = Vector2.zero;
		object simulation = constructor.Invoke(new object[3] { rocket, startLocation, angle });
		Vector2 lastPoint = Vector2.zero;
		bool hasPoint = false;
		for (int i = 0; i < iterations; i++)
		{
			object[] stepArgs = new object[1] { Color.clear };
			object value = stepMethod.Invoke(simulation, stepArgs);
			if (value is Vector2 vector)
			{
				lastPoint = vector;
				hasPoint = true;
				continue;
			}
			break;
		}
		if (!hasPoint || lastPoint.magnitude > (float)startLocation.planet.Radius + 500f)
		{
			return false;
		}
		impact = lastPoint.normalized * (float)startLocation.planet.Radius;
		return true;
	}

	private void HandleReturnRaiseOrienting(bool oriented)
	{
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
		_lastThrottle = 0f;
		if (!oriented)
		{
			return;
		}
		_state = State.ReturnRaising;
		_returnRaiseTicks = 0;
		IgniteEngines();
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		Log("返厂回收：逆行制动，持续抬升至目标半拱点");
	}

	private void HandleReturnRaising(float radialVelocity)
	{
		_returnRaiseTicks++;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		_lastThrottle = 1f;
		((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 1f;
		if (TryUpdateReturnPhaseError(out float apoapsisAltitude) && apoapsisAltitude >= _returnTargetApoapsisAltitude)
		{
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
			_lastThrottle = 0f;
			_returnSawAscent = radialVelocity > ReturnApexRadialSpeed;
			_state = State.ReturnCoastingToApex;
			Log("返厂回收：半拱点已提高到 " + apoapsisAltitude.ToString("F0") + "m，等待下一次半拱点修正落点");
			return;
		}
		if (_returnRaiseTicks > ReturnRaiseTimeoutTicks)
		{
			Log("返厂回收：未能把半拱点抬升至目标高度，已安全取消");
			Deactivate();
		}
	}

	private void HandleReturnCoastingToApex(float altitude)
	{
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
		_lastThrottle = 0f;
		if (HasPassedReturnApex(altitude))
		{
			_state = State.ReturnTargetOrienting;
			Log("返厂回收：已确认到达半拱点，开始计算发射场相位误差");
		}
	}

	private void HandleReturnTargetOrienting(bool oriented)
	{
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
		_lastThrottle = 0f;
		if (!TryUpdateReturnPhaseError(out float periapsisAltitude))
		{
			Log("返厂回收：无法预测轨道落点，已安全取消");
			Deactivate();
			return;
		}
		if (_returnAeroImpactDistanceMeters <= ReturnTargetImpactDistanceMeters && _returnCorrectionPasses > 0)
		{
			_returnAeroImpactStableSamples++;
			if (_returnAeroImpactStableSamples < ReturnAeroImpactStableSamplesRequired)
			{
				TraceReturnDiagnostic("Aero 落点稳定确认 " + _returnAeroImpactStableSamples + "/" + ReturnAeroImpactStableSamplesRequired + "，偏差=" + _returnAeroImpactDistanceMeters.ToString("F0") + "m");
				return;
			}
			ArmReturnTarget("Aero Trajectory 预测地表下降交点已稳定对准发射场，偏差=" + _returnAeroImpactDistanceMeters.ToString("F0") + "m");
			_returnCorrectionUp = Vector2.zero;
			_returnAlignmentTicks = 0;
			// 停止横向返厂制导；Burning/Landing 的返厂分支都会直接复用 HandleDirectLanding。
			_returnTargetArmed = false;
			IgniteEngines();
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
			_state = State.Burning;
			TraceReturnDiagnostic("Aero 落点已稳定命中发射场，优先径向对齐并提前进入默认制动");
			Log("返厂回收：停止轨道修正，优先径向对齐并提前调用默认着陆制动");
			return;
		}
		_returnAeroImpactStableSamples = 0;
		if (_returnCorrectionPasses >= ReturnCorrectionMaxPasses)
		{
			Log("返厂回收：空气落点偏差仍为 " + _returnAeroImpactDistanceMeters.ToString("F0") + "m，已停止返厂机动以避免错误着陆");
			Deactivate();
			return;
		}
		if (_returnCorrectionUp.sqrMagnitude <= 0.01f)
		{
			Double2 rawPosition = ((Obs<Double2>)(object)_worldLocation.position).Value;
			Vector2 radialUp = new Vector2((float)rawPosition.x, (float)rawPosition.y).normalized;
			_returnCorrectionUp = GetLaunchPadTangentDirection(radialUp);
			if (_returnCorrectionUp.sqrMagnitude <= 0.01f)
			{
				Log("返厂回收：发射场切向方向不可用，已安全取消");
				Deactivate();
				return;
			}
			_returnAlignmentTicks = 0;
			Log("返厂回收：已锁定发射场切向+前置角加速方向，最多等待 " + ReturnAlignmentTimeoutTicks + " 帧后点火");
			return;
		}
		_returnAlignmentTicks++;
		if (!oriented && _returnAlignmentTicks < ReturnAlignmentTimeoutTicks)
		{
			return;
		}
		if (!oriented)
		{
			Log("返厂回收：姿态对齐超时，按锁定发射场方向受限点火");
		}
		_returnCorrectionTicks = 0;
		_returnAlignmentTicks = 0;
		_returnCorrectionPasses++;
		_state = State.ReturnTargetCorrecting;
		IgniteEngines();
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		Log("返厂回收：空气落点偏差=" + _returnAeroImpactDistanceMeters.ToString("F0") + "m，角度=" + _returnPhaseErrorDegrees.ToString("F3") + "°，执行第 " + _returnCorrectionPasses + " 次修正");
	}

	private void HandleReturnTargetCorrecting()
	{
		_returnCorrectionTicks++;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		float phaseStrength = Mathf.Clamp01(Mathf.Abs(_returnPhaseErrorDegrees) / 45f);
		_lastThrottle = Mathf.Lerp(ReturnCorrectionMinimumThrottle, 1f, phaseStrength);
		((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = _lastThrottle;
		if (_returnCorrectionTicks >= ReturnCorrectionPulseTicks)
		{
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
			_lastThrottle = 0f;
			_returnCorrectionUp = Vector2.zero;
			_returnAlignmentTicks = 0;
			_returnAeroImpactValid = false;
			// 不再等待完整轨道周期；在当前半拱点附近立即重建轨道并根据新落点继续加速修正。
			_state = State.ReturnTargetOrienting;
			Log("返厂回收：加速脉冲结束，立即复核预测近拱点落点");
		}
	}

	private void HandleOrienting(bool oriented, float altitude, float radialVel)
	{
		if (oriented)
		{
			if (_resolvedMode == LandingMode.ConstantVelocity || _resolvedMode == LandingMode.SteppedDescent)
			{
				_state = State.Burning;
				IgniteEngines();
				((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
				Log("姿态对齐完成，直接开始减速");
			}
			else
			{
				_state = State.Waiting;
				Log("姿态对齐完成，等待点火窗口");
			}
		}
	}

	private void HandleWaiting(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float hoverReserve = (_resolvedMode == LandingMode.Default || _resolvedMode == LandingMode.HoverLanding) ? settings.HoverAltitude : 0f;
		float availableAltitude = Mathf.Max(altitude - hoverReserve, 0f);
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float margin = settings.TriggerThreshold;
		if (_resolvedMode == LandingMode.SuicideBurn)
		{
			margin = 1.08f;
		}
		else if (_resolvedMode == LandingMode.MarginSuicideBurn)
		{
			margin = Mathf.Max(settings.MarginBurnFactor, 1.15f);
		}

		// 不能只等理论制动距离：默认/自杀式在姿态尚未完全竖直、发动机尚未建立有效推力时会继续下落。
		// 统一额外预留至少 30 m 或 2.2 秒下降距离，避免实际点火比理论窗口晚而触地爆炸。
		float responseReserve = Mathf.Max(UniversalIgnitionMinimumReserve, Mathf.Max(vertSpeed, 0f) * UniversalIgnitionLeadSeconds);
		float triggerAltitude = CalculateStoppingDistance(vertSpeed, maxDecel, margin) + responseReserve;
		// 从扣除发动机/姿态响应余量后的剩余高度推导“还能安全容纳的最大下落速度”。
		// 只要实际速度越界，即使高度尚未达到旧触发线，也必须立即进入 Burning。
		float brakeEnvelopeAltitude = Mathf.Max(availableAltitude - responseReserve, 0f);
		float maximumSafeDownSpeed = CalculateSafeDescentSpeed(brakeEnvelopeAltitude, maxDecel, 0.5f, UniversalBrakeEnvelopeSafety);
		bool exceedsBrakeEnvelope = vertSpeed > maximumSafeDownSpeed + 0.5f;
		bool emergencyFastDescent = vertSpeed >= UniversalEmergencyBrakeSpeed;
		if (availableAltitude <= triggerAltitude || altitude <= UniversalApproachAltitude || exceedsBrakeEnvelope || emergencyFastDescent)
		{
			_state = State.Burning;
			IgniteEngines();
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
			Log("点火！高度=" + altitude.ToString("F0") + "m 速度=" + vertSpeed.ToString("F1") + "m/s 触发高度=" + triggerAltitude.ToString("F0") + "m");
		}
	}

	private float GetEffectiveThrustAccel(float thrustAccel, float angleDiff)
	{
		float angleRadians = Mathf.Abs(angleDiff) * ((float)Math.PI / 180f);
		return Mathf.Max(thrustAccel * Mathf.Cos(angleRadians), 0f);
	}

	private float CalculateStoppingDistance(float downwardSpeed, float maxDecel, float safetyMargin)
	{
		if (downwardSpeed <= 0f)
		{
			return 0f;
		}
		if (maxDecel <= MinimumControllableDecel)
		{
			return float.MaxValue;
		}
		return downwardSpeed * downwardSpeed / (2f * maxDecel) * Mathf.Max(safetyMargin, 1f);
	}

	private float CalculateSafeDescentSpeed(float altitude, float maxDecel, float landingSpeed, float safetyFactor = 0.78f)
	{
		if (altitude <= 0f || maxDecel <= MinimumControllableDecel)
		{
			return Mathf.Max(landingSpeed, 0.25f);
		}
		return Mathf.Max(landingSpeed, Mathf.Sqrt(2f * altitude * maxDecel * Mathf.Clamp(safetyFactor, 0.2f, 0.95f)));
	}

	private void ApplyVerticalSpeedControl(float targetDownSpeed, float actualDownSpeed, float gravity, float effectiveThrustAccel, float responseTime = VerticalResponseTime)
	{
		float response = Mathf.Max(responseTime, 0.1f);
		float requestedUpAccel = (actualDownSpeed - targetDownSpeed) / response;
		float throttle = (gravity + requestedUpAccel) / Mathf.Max(effectiveThrustAccel, 0.01f);
		_lastThrottle = Mathf.Clamp01(throttle);
		((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = _lastThrottle;
	}

	private void ApplyProtectedLandingSpeedControl(float altitude, float targetDownSpeed, float actualDownSpeed, float gravity, float effectiveThrustAccel, float landingSpeed, float responseTime)
	{
		// 高速紧急制动只作为一次短促恢复：20 m/s 触发，降至 12 m/s 后退出。
		// 退出后立即回到当前模式的经济目标速度，避免长期保持 20 m/s 附近而浪费燃料。
		if (actualDownSpeed >= UniversalEmergencyBrakeSpeed)
		{
			_highSpeedBrakeActive = true;
		}
		else if (_highSpeedBrakeActive && actualDownSpeed <= UniversalEmergencyBrakeReleaseSpeed)
		{
			_highSpeedBrakeActive = false;
		}
		if (_highSpeedBrakeActive)
		{
			targetDownSpeed = Mathf.Min(targetDownSpeed, UniversalEmergencyBrakeTargetSpeed);
		}
		// 将全部模式收敛到同一个近地速度包络，防止各分支在很低高度各自把油门算到零。
		if (altitude <= UniversalApproachAltitude)
		{
			float approachCap = Mathf.Lerp(Mathf.Max(landingSpeed, 1f), 3f, Mathf.Clamp01(altitude / UniversalApproachAltitude));
			targetDownSpeed = Mathf.Min(targetDownSpeed, approachCap);
		}
		if (altitude <= 8f)
		{
			targetDownSpeed = Mathf.Min(targetDownSpeed, 1f);
		}
		if (altitude <= UniversalTerminalHoldAltitude)
		{
			targetDownSpeed = Mathf.Min(targetDownSpeed, UniversalTerminalTargetSpeed);
		}
		ApplyVerticalSpeedControl(targetDownSpeed, actualDownSpeed, gravity, effectiveThrustAccel, responseTime);
		if (altitude <= UniversalTerminalHoldAltitude)
		{
			float hoverThrottleFloor = Mathf.Clamp01(gravity / Mathf.Max(effectiveThrustAccel, 0.01f) * UniversalTerminalMinHoverFraction);
			if (_lastThrottle < hoverThrottleFloor)
			{
				_lastThrottle = hoverThrottleFloor;
				((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = _lastThrottle;
			}
		}
	}

	private bool CompleteLandingIfSafe(float altitude, float vertSpeed, float landingSpeed, string message)
	{
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			// 返厂模式绝不在离地尚有距离时结束控制：必须真实贴地、双速度达标且连续确认多个物理帧。
				bool returnLateralSafe = _lastHorizSpeed <= ReturnFinalLateralSafeSpeed;
				bool returnVerticalSafe = Mathf.Abs(vertSpeed) <= ReturnFinalVerticalSafeSpeed;
				// 仅以控制高度（已 Clamp 到 0）判断会在坡地/火箭尺寸变化时失真；必须以原始地形净空与火箭半径确认真实接地。
				bool terrainContact = _lastTerrainClearance <= _lastRocketSizeRadius + ReturnFinalTerrainContactMargin;
				bool touchdownSafe = terrainContact && altitude <= ReturnFinalTouchdownAltitude && returnVerticalSafe && returnLateralSafe;
				_returnTouchdownStableTicks = touchdownSafe ? _returnTouchdownStableTicks + 1 : 0;
				if (_returnTouchdownStableTicks >= ReturnFinalTouchdownStableTicksRequired)
				{
					// 先直接写入零油门，再停用状态机，避免落地帧后因下一次 FixedUpdate 继续保持终端悬停油门。
					_lastThrottle = 0f;
					((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 0f;
					((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
					Deactivate();
					Log(message + "海拔=" + _lastSeaLevelAltitude.ToString("F2") + "m，净空=" + _lastTerrainClearance.ToString("F2") + "m，垂直=" + vertSpeed.ToString("F2") + "m/s，侧向=" + _lastHorizSpeed.ToString("F2") + "m/s");
					return true;
				}
			return false;
		}
		// 非返厂模式同样必须基于原始地形净空、双速度和连续物理帧确认接地，不能仅凭高度 <= 1 m 提前停机。
		bool lateralSafe = _lastHorizSpeed <= UniversalLateralSafeSpeed;
		bool verticalSafe = Mathf.Abs(vertSpeed) <= UniversalVerticalSafeSpeed;
		bool normalTerrainContact = _lastTerrainClearance <= _lastRocketSizeRadius + UniversalTerrainContactMargin;
		bool normalTouchdownSafe = normalTerrainContact && altitude <= UniversalTouchdownAltitude && lateralSafe && verticalSafe;
		_landingTouchdownStableTicks = normalTouchdownSafe ? _landingTouchdownStableTicks + 1 : 0;
		if (_landingTouchdownStableTicks >= UniversalTouchdownStableTicksRequired)
		{
			_lastThrottle = 0f;
			((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 0f;
			((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = false;
			Deactivate();
			Log(message + "海拔=" + _lastSeaLevelAltitude.ToString("F2") + "m，净空=" + _lastTerrainClearance.ToString("F2") + "m，垂直=" + vertSpeed.ToString("F2") + "m/s，侧向=" + _lastHorizSpeed.ToString("F2") + "m/s");
			return true;
		}
		return false;
	}

	private void HandleBurningByMode(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff, Vector2 horizVel, float horizSpeed, Vector2 radialUp, Double2 pos)
	{
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		if (altitude < 5f && vertSpeed > 5f)
		{
			_lastThrottle = 1f;
			((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = 1f;
			return;
		}
		switch (_resolvedMode)
		{
		case LandingMode.SuicideBurn:
			BurnSuicideBurn(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		case LandingMode.MarginSuicideBurn:
			BurnMarginSuicideBurn(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		case LandingMode.ConstantVelocity:
			BurnConstantVelocity(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		case LandingMode.HoverLanding:
			BurnHoverLanding(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		case LandingMode.SteppedDescent:
			BurnSteppedDescent(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		case LandingMode.ReturnToLaunch:
			BurnReturnToLaunch(altitude, vertSpeed, gravity, thrustAccel, angleDiff, horizVel, horizSpeed, radialUp, pos);
			break;
		default:
			BurnDefault(altitude, vertSpeed, gravity, thrustAccel, angleDiff);
			break;
		}
	}

	private void BurnDefault(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		if (!settings.EnableHover)
		{
			HandleDirectLanding(altitude, vertSpeed, gravity, effectiveThrust, maxDecel, settings.TargetLandingSpeed);
			return;
		}

		float heightAboveHover = Mathf.Max(altitude - settings.HoverAltitude, 0f);
		float targetSpeed = CalculateSafeDescentSpeed(heightAboveHover, maxDecel, settings.DescentSpeed, 0.62f);
		targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(settings.DescentSpeed * 4f, 12f));
		if (altitude <= settings.HoverAltitude + 4f)
		{
			targetSpeed = 0f;
		}
		ApplyVerticalSpeedControl(targetSpeed, vertSpeed, gravity, effectiveThrust, 0.3f);
		if (altitude <= settings.HoverAltitude + 3f && vertSpeed <= Mathf.Max(2f, settings.DescentSpeed + 0.8f))
		{
			_state = State.Hovering;
				Log("进入悬停 | 高度=" + altitude.ToString("F0") + "m");
		}
	}

	private void BurnSuicideBurn(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float targetSpeed = CalculateSafeDescentSpeed(altitude, maxDecel, settings.TargetLandingSpeed, 0.82f);
		if (altitude < TerminalControlAltitude)
		{
			targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(settings.TargetLandingSpeed, 2.5f, altitude / TerminalControlAltitude));
		}
		ApplyProtectedLandingSpeedControl(altitude, targetSpeed, vertSpeed, gravity, effectiveThrust, settings.TargetLandingSpeed, 0.18f);
		CompleteLandingIfSafe(altitude, vertSpeed, settings.TargetLandingSpeed, "自杀式点火着陆完成！");
	}

	private void BurnMarginSuicideBurn(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float targetSpeed = CalculateSafeDescentSpeed(altitude, maxDecel, settings.TargetLandingSpeed, 0.55f);
		if (altitude < settings.MarginSwitchAlt)
		{
			targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(settings.TargetLandingSpeed, 3f, altitude / Mathf.Max(settings.MarginSwitchAlt, 1f)));
		}
		ApplyProtectedLandingSpeedControl(altitude, targetSpeed, vertSpeed, gravity, effectiveThrust, settings.TargetLandingSpeed, 0.25f);
		CompleteLandingIfSafe(altitude, vertSpeed, settings.TargetLandingSpeed, "余量自杀式点火着陆完成！");
	}

	private void BurnConstantVelocity(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float targetSpeed = Mathf.Min(settings.ConstVelSafeSpeed, CalculateSafeDescentSpeed(altitude, maxDecel, settings.TargetLandingSpeed, 0.7f));
		if (altitude < TerminalControlAltitude)
		{
			targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(settings.TargetLandingSpeed, Mathf.Min(settings.ConstVelSafeSpeed, 2.5f), altitude / TerminalControlAltitude));
		}
		ApplyProtectedLandingSpeedControl(altitude, targetSpeed, vertSpeed, gravity, effectiveThrust, settings.TargetLandingSpeed, 0.38f);
		CompleteLandingIfSafe(altitude, vertSpeed, settings.TargetLandingSpeed, "恒速下降着陆完成！");
	}

	private void BurnHoverLanding(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float heightAboveHover = Mathf.Max(altitude - settings.HoverAltitude, 0f);
		float targetSpeed = Mathf.Min(10f, CalculateSafeDescentSpeed(heightAboveHover, maxDecel, 0.5f, 0.55f));
		if (heightAboveHover <= 4f)
		{
			targetSpeed = 0f;
		}
		ApplyVerticalSpeedControl(targetSpeed, vertSpeed, gravity, effectiveThrust, 0.28f);
		if (altitude <= settings.HoverAltitude + 3f && vertSpeed <= 1.8f)
		{
			_state = State.Hovering;
				Log("悬停着陆制动完成 | 高度=" + altitude.ToString("F0") + "m");
		}
	}

	private void BurnSteppedDescent(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		float stepSpeed = altitude > settings.Step1Alt ? settings.Step1MaxSpeed : (altitude > settings.Step2Alt ? settings.Step2MaxSpeed : (altitude > settings.Step3Alt ? settings.Step3MaxSpeed : settings.TargetLandingSpeed * 2.5f));
		float targetSpeed = Mathf.Min(stepSpeed, CalculateSafeDescentSpeed(altitude, maxDecel, settings.TargetLandingSpeed, 0.65f));
		if (altitude < TerminalControlAltitude)
		{
			targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(settings.TargetLandingSpeed, 2.5f, altitude / TerminalControlAltitude));
		}
		ApplyProtectedLandingSpeedControl(altitude, targetSpeed, vertSpeed, gravity, effectiveThrust, settings.TargetLandingSpeed, 0.3f);
		CompleteLandingIfSafe(altitude, vertSpeed, settings.TargetLandingSpeed, "阶梯式下降着陆完成！");
	}

	private void BurnReturnToLaunch(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff, Vector2 horizVel, float horizSpeed, Vector2 radialUp, Double2 pos)
	{
		float effectiveThrust = GetEffectiveThrustAccel(thrustAccel, angleDiff);
		float maxDecel = effectiveThrust - gravity;
		// 返厂落点稳定命中后不使用专属速度包络，直接使用默认安全制动距离闭环。
		HandleDirectLanding(altitude, vertSpeed, gravity, effectiveThrust, maxDecel, ReturnFinalLandingSpeed);
	}

	private void HandleHovering(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		float num = Mathf.Abs(angleDiff) * ((float)Math.PI / 180f);
		float num2 = thrustAccel * Mathf.Cos(num);
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			Vector2 navigationTarget = GetNavigationTarget();
			Double2 value = ((Obs<Double2>)(object)_worldLocation.position).Value;
			Vector2 position = new Vector2((float)value.x, (float)value.y);
			Vector2 radialUp = position.normalized;
			Vector2 targetOffset = navigationTarget - position;
			float horizontalError = (targetOffset - Vector2.Dot(targetOffset, radialUp) * radialUp).magnitude;
			if (horizontalError > 20f)
			{
				float targetSpeed = Mathf.Clamp((altitude - settings.HoverAltitude) * 0.18f, -1f, 1.5f);
				ApplyVerticalSpeedControl(targetSpeed, vertSpeed, gravity, num2, 0.35f);
				return;
			}
			_state = State.Landing;
				Log("返厂目标已对准，开始最终下降");
			return;
		}

		float hoverTargetSpeed = Mathf.Clamp((altitude - settings.HoverAltitude) * 0.2f, -1.5f, 2f);
		ApplyVerticalSpeedControl(hoverTargetSpeed, vertSpeed, gravity, num2, 0.35f);
		// 悬停模式的最终下降必须由 UI 的“开始着陆”按钮明确触发，不能在稳定后自行下落。
		_hoverStableTicks = Mathf.Abs(altitude - settings.HoverAltitude) <= 2f && Mathf.Abs(vertSpeed) <= 0.8f ? _hoverStableTicks + 1 : 0;
	}

	private void HandleLandingByMode(float altitude, float vertSpeed, float gravity, float thrustAccel, float angleDiff)
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		((Obs<bool>)(object)_rocket.throttle.throttleOn).Value = true;
		float num = Mathf.Abs(angleDiff) * ((float)Math.PI / 180f);
		float num2 = thrustAccel * Mathf.Cos(num);
		float maxDecel = num2 - gravity;
		if (_resolvedMode == LandingMode.ReturnToLaunch)
		{
			// 兼容从 Hovering 等状态进入 Landing 的路径：同样走默认直接着陆控制器。
			HandleDirectLanding(altitude, vertSpeed, gravity, num2, maxDecel, ReturnFinalLandingSpeed);
			return;
		}
		HandleDirectLanding(altitude, vertSpeed, gravity, num2, maxDecel, settings.TargetLandingSpeed);
	}

	private void HandleDirectLanding(float altitude, float vertSpeed, float gravity, float effectiveThrustAccel, float maxDecel, float landingSpeed)
	{
		bool returnFinalDescent = _resolvedMode == LandingMode.ReturnToLaunch && !_returnTargetArmed && (_state == State.Burning || _state == State.Landing);
		float controlAltitude = altitude;
		if (returnFinalDescent)
		{
				// Aero 模式才持续刷新空气阻力落点；公式模式避免在最终下降时因 Aero 缺失产生错误取消/诊断。
				if (!_returnUsingFormulaGuidance)
				{
					TryUpdateReturnPhaseError(out float _);
				}
			// 用“预留后的有效高度”计算安全速度：为混合制导姿态和发动机响应保留下降距离。
			float brakeReserve = Mathf.Max(ReturnFinalMinimumBrakeReserve, Mathf.Max(vertSpeed, 0f) * ReturnFinalBrakeReserveSeconds);
			controlAltitude = Mathf.Max(altitude - brakeReserve, 0f);
		}
		float targetSpeed = CalculateSafeDescentSpeed(controlAltitude, maxDecel, landingSpeed, 0.72f);
		if (returnFinalDescent && altitude <= ReturnFinalApproachAltitude)
		{
			// 接地前 15 m 无论横向速度是否已达标，都保持 ≤1.0 m/s 的缓降目标，防止控制器过早收油后自由落体。
			targetSpeed = Mathf.Min(targetSpeed, ReturnFinalVerticalSafeSpeed);
		}
		if (returnFinalDescent && altitude <= ReturnFinalTerminalHoldAltitude)
		{
			// 最后两米强制保持极低下沉速度；油门下限会在控制器计算后写入，避免出现 1–2 m 的空档自由落体。
			targetSpeed = Mathf.Min(targetSpeed, ReturnFinalTerminalTargetSpeed);
		}
		if (returnFinalDescent && _lastHorizSpeed > ReturnFinalLateralSafeSpeed)
		{
			// 横向速度未消除时进一步压低下沉速度，使发动机持续工作以完成对轨减速。
			float lateralDescentCap = altitude <= ReturnFinalLateralHoldAltitude
				? ReturnFinalLateralHoldDescentSpeed
				: Mathf.Lerp(ReturnFinalLateralHoldDescentSpeed, 4f, Mathf.Clamp01((altitude - ReturnFinalLateralHoldAltitude) / 100f));
			targetSpeed = Mathf.Min(targetSpeed, lateralDescentCap);
		}
		if (altitude < TerminalControlAltitude)
		{
			float terminalCap = Mathf.Lerp(landingSpeed, 2.5f, altitude / TerminalControlAltitude);
			targetSpeed = Mathf.Min(targetSpeed, terminalCap);
			if (returnFinalDescent && altitude <= ReturnFinalTouchdownAltitude + 1f)
			{
				// 接地前 1 m 始终保持严格的缓降目标，防止完成判定前油门提前回落。
				targetSpeed = Mathf.Min(targetSpeed, ReturnFinalLandingSpeed);
			}
		}
		ApplyProtectedLandingSpeedControl(altitude, targetSpeed, vertSpeed, gravity, effectiveThrustAccel, landingSpeed, 0.22f);
		if (returnFinalDescent && altitude <= ReturnFinalTerminalHoldAltitude)
		{
			// 即使当前垂直速度短暂低于目标，也不允许最终两米的油门降至零；保持接近悬停的推力到接地确认完成。
			float terminalThrottleFloor = Mathf.Clamp01(gravity / Mathf.Max(effectiveThrustAccel, 0.01f) * ReturnFinalTerminalMinHoverFraction);
			if (_lastThrottle < terminalThrottleFloor)
			{
				_lastThrottle = terminalThrottleFloor;
				((Obs<float>)(object)_rocket.throttle.throttlePercent).Value = _lastThrottle;
			}
		}
		CompleteLandingIfSafe(altitude, vertSpeed, landingSpeed, "着陆成功！");
	}

	private float CalculateTargetVertSpeed(float altitude, float vertSpeed, float maxDecel, float landingSpeed)
	{
		return Mathf.Min(vertSpeed, CalculateSafeDescentSpeed(altitude, maxDecel, landingSpeed));
	}
}
