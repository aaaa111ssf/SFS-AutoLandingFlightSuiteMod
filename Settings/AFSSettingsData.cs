namespace HoverLanderMod.Settings;

public class HoverLanderSettingsData
{
	public int SelectedMode = 0;

	public float TargetLandingSpeed = 0.5f;

	public float HoverAltitude = 50f;

	public float TriggerThreshold = 1.3f;

	public float MaxAngularVel = 60f;

	public float DescentSpeed = 1.5f;

	public float HorizontalStopThreshold = 0.3f;

	public float HeightP = 0.8f;

	public float HeightD = 0.5f;

	public bool UseTarget = false;

	public double TargetX = 0.0;

	public double TargetY = 0.0;

	public float NavGain = 2f;

	public float MaxNavTilt = 15f;

	public bool EnableHover = true;

	public bool DeployLegsOnLanding = true;

	// 0 = Aero Trajectory 空气阻力闭环；1 = ZIP 参考中的半拱点径向/逆向公式返厂。
	public int ReturnGuidanceAlgorithm = 0;

	// 关闭后仍保留高级参数窗口中的诊断文本，但不向游戏控制台输出运行日志。
	public bool EnableRuntimeLog = false;

	public float DeployLegsAtAltitude = 100f;

	public float ConstVelSafeSpeed = 5f;

	public float ConstVelHRef = 200f;

	public float Step1Alt = 2000f;

	public float Step1MaxSpeed = 20f;

	public float Step2Alt = 500f;

	public float Step2MaxSpeed = 10f;

	public float Step3Alt = 100f;

	public float Step3MaxSpeed = 5f;

	public float MarginBurnFactor = 1.8f;

	public float MarginSwitchAlt = 50f;

	public bool ShowGameUI = true;
}
