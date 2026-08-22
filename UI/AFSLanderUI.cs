using System;
using HoverLanderMod.Settings;
using SFS.UI.ModGUI;
using SFS.World;
using UITools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HoverLanderMod.UI;

public static class HoverLanderUI
{
	private const int MainWindowWidth = 340;
	private const int MainWindowHeight = 660;
	private const int MainWindowCollapsedHeight = 45;
	private const int AdvancedWindowWidth = 620;
	private const int AdvancedWindowHeight = 790;

	private static ClosableWindow _window;
	private static ClosableWindow _advancedWindow;
	private static bool _created;
	private static bool _collapsed;
	private static int _currentModeIndex;

	private static Label _modeLabel;
	private static Label _altLabel;
	private static Label _horizVelLabel;
	private static Label _vertVelLabel;
	private static Label _stageLabel;
	private static Label _throttleLabel;
	private static Button _modeLeftBtn;
	private static Button _modeRightBtn;
	private static Button _activateBtn;
	private static Button _startLandingBtn;
	private static Button _cancelBtn;
	private static Button _advancedToggleBtn;
	private static Button _hoverToggleBtn;
	private static Button _autoLegsToggleBtn;
	private static GameObject _mainContentHolder;

	private static Label _advancedStatusLabel;
	private static Label _advancedPositionLabel;
	private static Label _advancedHeightLabel;
	private static Label _advancedVelocityCartesianLabel;
	private static Label _advancedVelocityPolarLabel;
	private static Label _advancedAttitudeLabel;
	private static Label _advancedOrbitValidityLabel;
	private static Label _advancedOrbitShapeLabel;
	private static Label _advancedOrbitEnergyLabel;
	private static Label _advancedOrbitApsisLabel;
	private static Label _advancedImpactLabel;
	private static Label _advancedFormulaAngleLabel;
	private static Label _advancedFormulaDvLabel;
	private static Label _advancedGuidanceLabel;
	private static Label _advancedCorrectionLabel;
	private static Label _advancedApexLabel;
	private static Label _advancedMessageLabel;

	public static void Create()
	{
		if (_created)
		{
			return;
		}
		_created = true;
		GameObject mainHolder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "AFS_Lander_UIHolder");
		_window = UIToolsBuilder.CreateClosableWindow(mainHolder.transform, Builder.GetRandomID(), MainWindowWidth, MainWindowHeight, -300, 0, true, false, 0.8f, "AFS-Lander", minimized: true);
		PositionSaver.RegisterPermanentSaving(_window, "AFS-Lander.UI");
		_window.OnMinimizedChangedEvent += OnMinimizedChanged;
		BuildMainWindow();

		GameObject advancedHolder = Builder.CreateHolder(Builder.SceneToAttach.CurrentScene, "AFS_AdvancedParameters_Holder");
		_advancedWindow = UIToolsBuilder.CreateClosableWindow(advancedHolder.transform, Builder.GetRandomID(), AdvancedWindowWidth, AdvancedWindowHeight, 185, 0, true, false, 0.88f, "高级参数", minimized: false);
		PositionSaver.RegisterPermanentSaving(_advancedWindow, "AFS-Lander.AdvancedParameters");
		BuildAdvancedWindow();
		((GUIElement)_advancedWindow).Active = false;

		_currentModeIndex = Mathf.Clamp(ModSettings<HoverLanderSettingsData>.settings.SelectedMode, 0, AutopilotManager.ModeNames.Length - 1);
		if (ModSettings<HoverLanderSettingsData>.settings.SelectedMode != _currentModeIndex)
		{
			ModSettings<HoverLanderSettingsData>.settings.SelectedMode = _currentModeIndex;
			SafeSave();
		}
		UpdateModeDisplay();
		ApplyCollapseState();
	}

	private static void BuildMainWindow()
	{
		Transform childrenHolder = _window.ChildrenHolder;
		_mainContentHolder = new GameObject("AFS_Lander_MainContent");
		_mainContentHolder.transform.SetParent(childrenHolder, false);
		RectTransform contentRect = _mainContentHolder.AddComponent<RectTransform>();
		contentRect.anchorMin = new Vector2(0.5f, 1f);
		contentRect.anchorMax = new Vector2(0.5f, 1f);
		contentRect.pivot = new Vector2(0.5f, 1f);
		contentRect.anchoredPosition = new Vector2(0f, -46f);
		contentRect.sizeDelta = new Vector2(300f, 620f);

		Transform parent = _mainContentHolder.transform;
		const int width = 300;
		int y = 0;
		Builder.CreateLabel(parent, width - 90, 25, -45, y, "着陆模式");
		y -= 34;
		_modeLeftBtn = Builder.CreateButton(parent, 40, 32, -126, y, (Action)OnModeLeft, "<");
		_modeLabel = Builder.CreateLabel(parent, width - 96, 32, 0, y, "默认");
		_modeRightBtn = Builder.CreateButton(parent, 40, 32, 126, y, (Action)OnModeRight, ">");
		y -= 42;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 21;
		Builder.CreateLabel(parent, width, 24, 0, y, "实时飞行数据");
		y -= 30;
		_altLabel = Builder.CreateLabel(parent, width, 24, 0, y, "高度: -- m");
		y -= 27;
		_horizVelLabel = Builder.CreateLabel(parent, width, 24, 0, y, "水平速度: -- m/s");
		y -= 27;
		_vertVelLabel = Builder.CreateLabel(parent, width, 24, 0, y, "垂直速度: -- m/s");
		y -= 27;
		_stageLabel = Builder.CreateLabel(parent, width, 24, 0, y, "阶段: 就绪");
		y -= 27;
		_throttleLabel = Builder.CreateLabel(parent, width, 24, 0, y, "油门: -- %");
		y -= 34;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 21;
		Builder.CreateLabel(parent, width, 24, 0, y, "自动驾驶");
		y -= 31;
		_activateBtn = Builder.CreateButton(parent, width, 36, 0, y, (Action)OnActivate, "开启自动着陆");
		_startLandingBtn = Builder.CreateButton(parent, width, 36, 0, y, (Action)OnStartLanding, "开始着陆");
		((GUIElement)_startLandingBtn).Active = false;
		y -= 44;
		_cancelBtn = Builder.CreateButton(parent, width, 36, 0, y, (Action)OnCancel, "取消自动着陆");
		((GUIElement)_cancelBtn).Active = false;
		y -= 49;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 21;
		Builder.CreateLabel(parent, width, 24, 0, y, "快捷控制");
		y -= 31;
		_hoverToggleBtn = Builder.CreateButton(parent, 142, 34, -76, y, (Action)ToggleDefaultHover, "默认悬停: ON");
		_autoLegsToggleBtn = Builder.CreateButton(parent, 142, 34, 76, y, (Action)ToggleAutoLegs, "自动腿: ON");
		y -= 45;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 22;
		_advancedToggleBtn = Builder.CreateButton(parent, width, 36, 0, y, (Action)ToggleAdvancedParameters, "打开高级参数");
		UpdateQuickControlText();
	}

	private static void BuildAdvancedWindow()
	{
		Transform childrenHolder = _advancedWindow.ChildrenHolder;
		GameObject contentHolder = new GameObject("AFS_AdvancedParameters_Content");
		contentHolder.transform.SetParent(childrenHolder, false);
		RectTransform contentRect = contentHolder.AddComponent<RectTransform>();
		contentRect.anchorMin = new Vector2(0.5f, 1f);
		contentRect.anchorMax = new Vector2(0.5f, 1f);
		contentRect.pivot = new Vector2(0.5f, 1f);
		contentRect.anchoredPosition = new Vector2(0f, -46f);
		contentRect.sizeDelta = new Vector2(580f, 735f);

		Transform parent = contentHolder.transform;
		const int width = 580;
		int y = 0;
		Builder.CreateLabel(parent, width, 24, 0, y, "实时返厂、轨道与公式遥测");
		y -= 30;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 19;
		Builder.CreateLabel(parent, width, 22, 0, y, "飞行状态");
		y -= 25;
		_advancedStatusLabel = Builder.CreateLabel(parent, width, 21, 0, y, "状态: --");
		y -= 23;
		_advancedPositionLabel = Builder.CreateLabel(parent, width, 21, 0, y, "位置: --");
		y -= 23;
		_advancedHeightLabel = Builder.CreateLabel(parent, width, 21, 0, y, "高度: --");
		y -= 23;
		_advancedVelocityCartesianLabel = Builder.CreateLabel(parent, width, 21, 0, y, "速度分量: --");
		y -= 23;
		_advancedVelocityPolarLabel = Builder.CreateLabel(parent, width, 21, 0, y, "径向/切向: --");
		y -= 23;
		_advancedAttitudeLabel = Builder.CreateLabel(parent, width, 21, 0, y, "姿态与油门: --");
		y -= 29;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 19;
		Builder.CreateLabel(parent, width, 22, 0, y, "火箭轨道（二体实时估算）");
		y -= 25;
		_advancedOrbitValidityLabel = Builder.CreateLabel(parent, width, 21, 0, y, "轨道有效: --");
		y -= 23;
		_advancedOrbitShapeLabel = Builder.CreateLabel(parent, width, 21, 0, y, "轨道形状: --");
		y -= 23;
		_advancedOrbitEnergyLabel = Builder.CreateLabel(parent, width, 21, 0, y, "轨道能量: --");
		y -= 23;
		_advancedOrbitApsisLabel = Builder.CreateLabel(parent, width, 21, 0, y, "近远拱点: --");
		y -= 29;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 19;
		Builder.CreateLabel(parent, width, 22, 0, y, "返厂落点与参考公式");
		y -= 25;
		_advancedImpactLabel = Builder.CreateLabel(parent, width, 21, 0, y, "Aero Trajectory 落点: --");
		y -= 23;
		_advancedFormulaAngleLabel = Builder.CreateLabel(parent, width, 21, 0, y, "Δθ: --");
		y -= 23;
		_advancedFormulaDvLabel = Builder.CreateLabel(parent, width, 21, 0, y, "Δv 估算: --");
		y -= 29;
		Builder.CreateSeparator(parent, width, 0, y);
		y -= 19;
		Builder.CreateLabel(parent, width, 22, 0, y, "实际制导执行");
		y -= 25;
		_advancedGuidanceLabel = Builder.CreateLabel(parent, width, 21, 0, y, "引导矢量: --");
		y -= 23;
		_advancedCorrectionLabel = Builder.CreateLabel(parent, width, 21, 0, y, "修正脉冲: --");
		y -= 23;
		_advancedApexLabel = Builder.CreateLabel(parent, width, 21, 0, y, "半拱点: --");
		y -= 25;
		_advancedMessageLabel = Builder.CreateLabel(parent, width, 42, 0, y, "诊断: 等待数据");
	}

	private static void OnMinimizedChanged()
	{
		ApplyCollapseState();
	}

	private static void ApplyCollapseState()
	{
		if (_window == null)
		{
			return;
		}
		_collapsed = _window.Minimized;
		if ((Object)(object)_mainContentHolder != (Object)null)
		{
			_mainContentHolder.SetActive(!_collapsed);
		}
		if (!_collapsed)
		{
			_window.Size = new Vector2(MainWindowWidth, MainWindowHeight);
		}
		else
		{
			_window.Size = new Vector2(MainWindowWidth, MainWindowCollapsedHeight);
		}
	}

	private static void ToggleDefaultHover()
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		settings.EnableHover = !settings.EnableHover;
		SafeSave();
		UpdateQuickControlText();
	}

	private static void ToggleAutoLegs()
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		settings.DeployLegsOnLanding = !settings.DeployLegsOnLanding;
		SafeSave();
		UpdateQuickControlText();
	}

	private static void UpdateQuickControlText()
	{
		HoverLanderSettingsData settings = ModSettings<HoverLanderSettingsData>.settings;
		if (_hoverToggleBtn != null)
		{
			_hoverToggleBtn.Text = settings.EnableHover ? "默认悬停: ON" : "默认悬停: OFF";
		}
		if (_autoLegsToggleBtn != null)
		{
			_autoLegsToggleBtn.Text = settings.DeployLegsOnLanding ? "自动腿: ON" : "自动腿: OFF";
		}
	}

	private static void ToggleAdvancedParameters()
	{
		if (_advancedWindow == null)
		{
			return;
		}
		bool nextVisible = !((GUIElement)_advancedWindow).Active;
		((GUIElement)_advancedWindow).Active = nextVisible;
		UpdateAdvancedToggleText();
	}

	private static void UpdateAdvancedToggleText()
	{
		if (_advancedToggleBtn != null)
		{
			bool visible = _advancedWindow != null && ((GUIElement)_advancedWindow).Active;
			_advancedToggleBtn.Text = visible ? "关闭高级参数" : "打开高级参数";
		}
	}

	private static void OnModeLeft()
	{
		if ((Object)(object)AutopilotManager.Main == (Object)null || AutopilotManager.Main.CurrentState == AutopilotManager.State.Idle)
		{
			_currentModeIndex--;
			if (_currentModeIndex < 0)
			{
				_currentModeIndex = AutopilotManager.ModeNames.Length - 1;
			}
			ModSettings<HoverLanderSettingsData>.settings.SelectedMode = _currentModeIndex;
			SafeSave();
			UpdateModeDisplay();
		}
	}

	private static void OnModeRight()
	{
		if ((Object)(object)AutopilotManager.Main == (Object)null || AutopilotManager.Main.CurrentState == AutopilotManager.State.Idle)
		{
			_currentModeIndex++;
			if (_currentModeIndex >= AutopilotManager.ModeNames.Length)
			{
				_currentModeIndex = 0;
			}
			ModSettings<HoverLanderSettingsData>.settings.SelectedMode = _currentModeIndex;
			SafeSave();
			UpdateModeDisplay();
		}
	}

	private static void UpdateModeDisplay()
	{
		_currentModeIndex = Mathf.Clamp(_currentModeIndex, 0, AutopilotManager.ModeNames.Length - 1);
		if (_modeLabel != null)
		{
			_modeLabel.Text = AutopilotManager.ModeNames[_currentModeIndex];
		}
	}

	private static void OnActivate()
	{
		if ((Object)(object)AutopilotManager.Main != (Object)null)
		{
			AutopilotManager.Main.Activate();
		}
	}

	private static void OnStartLanding()
	{
		if ((Object)(object)AutopilotManager.Main != (Object)null)
		{
			AutopilotManager.Main.StartLanding();
		}
	}

	private static void OnCancel()
	{
		if ((Object)(object)AutopilotManager.Main != (Object)null)
		{
			AutopilotManager.Main.Deactivate();
		}
	}

	public static void Show()
	{
		if (_window != null)
		{
			((GUIElement)_window).Active = true;
			ApplyCollapseState();
		}
	}

	public static void Hide()
	{
		if (_window != null)
		{
			((GUIElement)_window).Active = false;
		}
		if (_advancedWindow != null)
		{
			((GUIElement)_advancedWindow).Active = false;
		}
	}

	public static void UpdateDisplay()
	{
		if (!_created || (Object)(object)AutopilotManager.Main == (Object)null || (Object)(object)GameManager.main == (Object)null)
		{
			return;
		}
		try
		{
			AutopilotManager manager = AutopilotManager.Main;
			if (_window != null && ((GUIElement)_window).Active)
			{
				UpdateMainDisplay(manager);
			}
			if (_advancedWindow != null && ((GUIElement)_advancedWindow).Active)
			{
				UpdateAdvancedDisplay(manager);
			}
		}
		catch (Exception)
		{
		}
	}

	private static void UpdateMainDisplay(AutopilotManager manager)
	{
		AutopilotManager.State currentState = manager.CurrentState;
		if (_stageLabel != null)
		{
			_stageLabel.Text = "阶段: " + GetStateDescription(currentState);
		}
		if (_altLabel != null)
		{
			_altLabel.Text = "海拔高度: " + Format(manager.CurrentSeaLevelAltitude) + " m";
		}
		if (_horizVelLabel != null)
		{
			_horizVelLabel.Text = "水平速度: " + Format(manager.CurrentHorizontalSpeed) + " m/s";
		}
		if (_vertVelLabel != null)
		{
			_vertVelLabel.Text = "垂直速度: " + Format(manager.CurrentVertSpeed) + " m/s";
		}
		if (_throttleLabel != null)
		{
			_throttleLabel.Text = currentState == AutopilotManager.State.Idle ? "油门: -- %" : "油门: " + Format(manager.CurrentThrottle * 100f) + " %";
		}
		if (_modeLabel != null)
		{
			string mode = currentState == AutopilotManager.State.Idle ? AutopilotManager.ModeNames[_currentModeIndex] : AutopilotManager.ModeNames[(int)manager.ResolvedMode];
			_modeLabel.Text = currentState == AutopilotManager.State.Idle ? mode : "[锁定] " + mode;
		}
		UpdateButtonVisibility(manager);
		UpdateAdvancedToggleText();
		UpdateQuickControlText();
	}

	private static void UpdateAdvancedDisplay(AutopilotManager manager)
	{
		if (_advancedStatusLabel == null)
		{
			return;
		}
		_advancedStatusLabel.Text = "状态: " + GetStateDescription(manager.CurrentState) + " | 模式: " + AutopilotManager.ModeNames[(int)manager.ResolvedMode] + " | 返厂算法: " + manager.ReturnGuidanceAlgorithmName + " | 引擎: " + Format(manager.CurrentThrottle * 100f) + " %";
		_advancedPositionLabel.Text = "位置坐标: X=" + Format(manager.CurrentWorldPosition.x) + " m | Y=" + Format(manager.CurrentWorldPosition.y) + " m | r=" + Format(manager.CurrentRadius) + " m";
		_advancedHeightLabel.Text = "海拔高度=" + Format(manager.CurrentSeaLevelAltitude) + " m | 地形净空=" + Format(manager.CurrentTerrainClearance) + " m | 控制净空=" + Format(manager.CurrentAltitude) + " m";
		_advancedVelocityCartesianLabel.Text = "火箭速度分量: Vx=" + Format(manager.CurrentWorldVelocity.x) + " m/s | Vy=" + Format(manager.CurrentWorldVelocity.y) + " m/s | |V|=" + Format(manager.CurrentTotalSpeed) + " m/s";
		_advancedVelocityPolarLabel.Text = "径向/切向速度: Vr=" + Format(manager.CurrentRadialVelocity) + " m/s | Vt=" + Format(manager.CurrentTangentialVelocity) + " m/s | 向下=" + Format(manager.CurrentVertSpeed) + " m/s";
		_advancedAttitudeLabel.Text = "实际侧向速度=" + Format(manager.CurrentHorizontalSpeed) + " m/s | 接地门限: Vt≤0.8000、Vd≤1.0000";
		if (manager.OrbitTelemetryValid)
		{
			_advancedOrbitValidityLabel.Text = "轨道有效: 是 | 真近点角 ν=" + Format(manager.OrbitTrueAnomalyDegrees) + " ° | 半拱点判据: |ν-180°|";
			_advancedOrbitShapeLabel.Text = "轨道形状: e=" + Format(manager.OrbitEccentricity) + " | 半通径 p=" + Format(manager.OrbitSemiLatusRectum) + " m";
			_advancedOrbitEnergyLabel.Text = "比轨道能 ε=" + Format(manager.OrbitSpecificEnergy) + " m²/s² | 当前半径=" + Format(manager.CurrentRadius) + " m";
			_advancedOrbitApsisLabel.Text = "预估远拱点=" + Format(manager.OrbitApoapsisAltitude) + " m | 预估近拱点=" + Format(manager.OrbitPeriapsisAltitude) + " m";
		}
		else
		{
			_advancedOrbitValidityLabel.Text = "轨道有效: 否（当前状态为逃逸/退化或数据不足）";
			_advancedOrbitShapeLabel.Text = "轨道形状: --";
			_advancedOrbitEnergyLabel.Text = "比轨道能: --";
			_advancedOrbitApsisLabel.Text = "预估近远拱点: --";
		}
		if (manager.UsesFormulaReturnGuidance)
		{
			_advancedImpactLabel.Text = "公式地表交点: Δθ=" + Format(manager.FormulaLandingErrorDegrees) + " ° | 等效地表偏差=" + Format(manager.ReturnAeroImpactDistanceMeters) + " m | ν=" + Format(manager.FormulaTrueAnomalyDegrees) + " °";
			_advancedFormulaAngleLabel.Text = "ZIP 公式: Δvᵣ≈Δθ·vₐ·(1-e)/(1+e) | 径向 Δv=" + Format(manager.FormulaRadialDeltaV) + " m/s";
			_advancedFormulaDvLabel.Text = "合成点火: 逆向 Δv=" + Format(manager.FormulaRetrogradeDeltaV) + " m/s | |Δv|=" + Format(manager.FormulaBurnDeltaV) + " m/s";
		}
		else
		{
			_advancedImpactLabel.Text = "Aero Trajectory: " + (manager.ReturnAeroTrajectoryDetected ? "已检测" : "未检测/未运行") + " | 落点=(" + Format(manager.ReturnAeroImpactPosition.x) + ", " + Format(manager.ReturnAeroImpactPosition.y) + ") m | 地表偏差=" + Format(manager.ReturnAeroImpactDistanceMeters) + " m";
			_advancedFormulaAngleLabel.Text = "参考公式 Δθ: " + Format(manager.ReturnFormulaAngleErrorRadians) + " rad | " + Format(manager.ReturnAeroImpactErrorDegrees) + " ° | Δvᵣ≈Δθ·vₐ·(1-e)/(1+e)";
			_advancedFormulaDvLabel.Text = "公式 Δv 估算: 径向=" + Format(manager.ReturnFormulaRadialDvEstimate) + " m/s | 逆向=" + Format(manager.ReturnFormulaRetrogradeDvEstimate) + " m/s | 合成=" + Format(manager.ReturnFormulaCombinedDvEstimate) + " m/s";
		}
		_advancedGuidanceLabel.Text = "实际引导矢量: X=" + Format(manager.ReturnCorrectionDirection.x) + " | Y=" + Format(manager.ReturnCorrectionDirection.y) + " | 落点制导已启用=" + (manager.ReturnTargetArmed ? "是" : "否");
		if (manager.UsesFormulaReturnGuidance)
		{
			_advancedCorrectionLabel.Text = "公式脉冲: 轮次=" + manager.ReturnCorrectionPasses + "/3 | 当前=" + manager.FormulaBurnProgressTicks + "/" + manager.FormulaBurnDurationTicks + " 帧 | 半拱点窗口=±5.0000°";
		}
		else
		{
			_advancedCorrectionLabel.Text = "修正脉冲: 轮次=" + manager.ReturnCorrectionPasses + "/12 | 当前=" + manager.ReturnCorrectionPulseProgressTicks + "/120 帧 | 对齐=" + manager.ReturnAlignmentTicks + "/20 帧 | 稳定=" + manager.ReturnAeroImpactStableSamples + "/3";
		}
		_advancedApexLabel.Text = "半拱点数据: 峰值高度=" + Format(manager.ReturnApexPeakAltitude) + " m | 目标抬升高度=" + Format(manager.ReturnTargetApoapsisAltitude) + " m";
		string diagnostic = manager.ReturnDiagnosticMessage ?? "--";
		_advancedMessageLabel.Text = "诊断: " + diagnostic;
	}

	private static string Format(float value)
	{
		return float.IsNaN(value) || float.IsInfinity(value) ? "--" : value.ToString("F4");
	}

	private static void UpdateButtonVisibility(AutopilotManager manager)
	{
		bool idle = manager.CurrentState == AutopilotManager.State.Idle;
		bool hovering = manager.CurrentState == AutopilotManager.State.Hovering;
		if (_activateBtn != null)
		{
			((GUIElement)_activateBtn).Active = idle;
		}
		if (_startLandingBtn != null)
		{
			((GUIElement)_startLandingBtn).Active = hovering;
		}
		if (_cancelBtn != null)
		{
			((GUIElement)_cancelBtn).Active = !idle;
		}
		if (_modeLeftBtn != null)
		{
			((GUIElement)_modeLeftBtn).Active = idle;
		}
		if (_modeRightBtn != null)
		{
			((GUIElement)_modeRightBtn).Active = idle;
		}
	}

	private static string GetStateDescription(AutopilotManager.State state)
	{
		return state switch
		{
			AutopilotManager.State.Idle => "就绪",
			AutopilotManager.State.WaitingDescent => "等待下降",
			AutopilotManager.State.Orienting => "姿态对齐中",
			AutopilotManager.State.Waiting => "等待点火",
			AutopilotManager.State.Burning => "减速中",
			AutopilotManager.State.Hovering => "悬停中",
			AutopilotManager.State.Landing => "最终着陆",
			AutopilotManager.State.ReturnRaiseOrienting => "返厂：顺行姿态对齐",
			AutopilotManager.State.ReturnRaising => "返厂：闭环抬升半拱点",
			AutopilotManager.State.ReturnCoastingToApex => "返厂：滑行至半拱点",
			AutopilotManager.State.ReturnTargetOrienting => "返厂：计算落点相位",
			AutopilotManager.State.ReturnTargetCorrecting => "返厂：修正发射场落点",
			_ => "就绪"
		};
	}

	private static void SafeSave()
	{
		if (HoverLanderSettings.Instance != null)
		{
			HoverLanderSettings.Instance.PublicSave();
		}
	}
}
