using System;
using HoverLanderMod.Settings;
using SFS.UI.ModGUI;
using UITools;
using UnityEngine;
using UnityEngine.Events;
using HorizontalOrVerticalLayoutGroup = UnityEngine.UI.HorizontalOrVerticalLayoutGroup;
using LayoutGroup = UnityEngine.UI.LayoutGroup;
using RectOffset = UnityEngine.RectOffset;
using Object = UnityEngine.Object;
using ModGuiType = SFS.UI.ModGUI.Type;

namespace HoverLanderMod.UI;

public static class HoverLanderSettingsMenu
{
	public static void Register()
	{
		ConfigurationMenu.Add("Auto-landing Flight Suite", new(string, Func<Transform, GameObject>)[4]
		{
			("Landing", CreateLandingSettingsPage),
			("Navigation", CreateNavigationSettingsPage),
			("Mode", CreateModeSettingsPage),
			("Advanced", CreateAdvancedSettingsPage)
		});
	}

	private static Container CreateContentHolder(Box box, Vector2Int boxSize)
	{
		Container val = Builder.CreateContainer(((GUIElement)box).rectTransform, 0, 0);
		((GUIElement)val).Size = new Vector2((float)boxSize.x, (float)boxSize.y);
		((GUIElement)val).Position = Vector2.zero;
		return val;
	}

	private static void SafeSave()
	{
		if (HoverLanderSettings.Instance != null)
		{
			HoverLanderSettings.Instance.PublicSave();
		}
	}

	private static void DisableChildControl(Transform container)
	{
		HorizontalOrVerticalLayoutGroup component = ((Component)container).GetComponent<HorizontalOrVerticalLayoutGroup>();
		if ((Object)(object)component != (Object)null)
		{
			component.childControlWidth = false;
			component.childControlHeight = false;
			component.childScaleWidth = false;
			component.childScaleHeight = false;
			component.childForceExpandWidth = false;
			component.childForceExpandHeight = false;
		}
	}

	private static Slider CreateSliderRow(Transform parent, int totalW, string labelText, float currentValue, float min, float max, bool wholeNumbers, UnityAction<float> onChange, Func<float, string> formatValue)
	{
		Container val = Builder.CreateContainer(parent, 0, 0);
		((GUIElement)val).Size = new Vector2((float)totalW, 40f);
		HorizontalOrVerticalLayoutGroup val2 = val.CreateLayoutGroup((ModGuiType)1, (TextAnchor)3, 5f, (RectOffset)null, true);
		((LayoutGroup)val2).padding = new RectOffset(5, 5, 2, 2);
		DisableChildControl(((GUIElement)val).rectTransform);
		int num = Mathf.RoundToInt((float)totalW * 0.45f);
		Builder.CreateLabel(((GUIElement)val).rectTransform, num, 35, 0, 0, labelText);
		int num2 = totalW - num - 15;
		Slider val3 = Builder.CreateSlider(((GUIElement)val).rectTransform, num2, currentValue, (min, max), wholeNumbers, onChange, formatValue);
		((GUIElement)val3).Size = new Vector2((float)num2, 35f);
		return val3;
	}

	private static Button CreateToggleRow(Transform parent, int totalW, string labelText, bool currentVal, Action onToggle)
	{
		Container val = Builder.CreateContainer(parent, 0, 0);
		((GUIElement)val).Size = new Vector2((float)totalW, 35f);
		HorizontalOrVerticalLayoutGroup val2 = val.CreateLayoutGroup((ModGuiType)1, (TextAnchor)3, 5f, (RectOffset)null, true);
		((LayoutGroup)val2).padding = new RectOffset(5, 5, 2, 2);
		DisableChildControl(((GUIElement)val).rectTransform);
		int num = totalW - 100;
		Builder.CreateLabel(((GUIElement)val).rectTransform, num, 30, 0, 0, labelText);
		return Builder.CreateButton(((GUIElement)val).rectTransform, 90, 30, 0, 0, onToggle, currentVal ? "ON" : "OFF");
	}

	private static void CreateTitle(Transform parent, int totalW, string text)
	{
		Label val = Builder.CreateLabel(parent, totalW, 25, 0, 0, text);
	}

	private static void CreateSep(Transform parent, int totalW)
	{
		Builder.CreateSeparator(parent, totalW, 0, 0);
	}

	private static void CreateNote(Transform parent, int totalW, string text)
	{
		Builder.CreateLabel(parent, totalW, 20, 0, 0, text);
	}

	private static GameObject CreateLandingSettingsPage(Transform parent)
	{
		Vector2Int contentSize = ConfigurationMenu.ContentSize;
		Box val = Builder.CreateBox(parent, contentSize.x, contentSize.y, 0, 0, 0.3f);
		Container val2 = CreateContentHolder(val, contentSize);
		HorizontalOrVerticalLayoutGroup val3 = val2.CreateLayoutGroup((ModGuiType)0, (TextAnchor)1, 4f, new RectOffset(10, 10, 8, 8), true);
		DisableChildControl(((GUIElement)val2).rectTransform);
		int totalW = contentSize.x - 20;
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Landing Parameters --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Land Speed (m/s):", ModSettings<HoverLanderSettingsData>.settings.TargetLandingSpeed, 0.1f, 10f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.TargetLandingSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F1") + " m/s");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Hover Alt (m):", ModSettings<HoverLanderSettingsData>.settings.HoverAltitude, 5f, 500f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.HoverAltitude = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Descent (m/s):", ModSettings<HoverLanderSettingsData>.settings.DescentSpeed, 0.5f, 10f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.DescentSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F1") + " m/s");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Ignition Thr:", ModSettings<HoverLanderSettingsData>.settings.TriggerThreshold, 0.1f, 0.95f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.TriggerThreshold = v;
			SafeSave();
		}, (float v) => v.ToString("F2"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Max AngVel (deg/s):", ModSettings<HoverLanderSettingsData>.settings.MaxAngularVel, 5f, 180f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.MaxAngularVel = v;
			SafeSave();
		}, (float v) => v.ToString("F0"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Horiz Stop (m/s):", ModSettings<HoverLanderSettingsData>.settings.HorizontalStopThreshold, 0.1f, 5f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.HorizontalStopThreshold = v;
			SafeSave();
		}, (float v) => v.ToString("F2"));
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Hover PID --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Proportional P:", ModSettings<HoverLanderSettingsData>.settings.HeightP, 0.05f, 5f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.HeightP = v;
			SafeSave();
		}, (float v) => v.ToString("F2"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Derivative D:", ModSettings<HoverLanderSettingsData>.settings.HeightD, 0f, 5f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.HeightD = v;
			SafeSave();
		}, (float v) => v.ToString("F2"));
		return ((GUIElement)val).gameObject;
	}

	private static GameObject CreateNavigationSettingsPage(Transform parent)
	{
		Vector2Int contentSize = ConfigurationMenu.ContentSize;
		Box val = Builder.CreateBox(parent, contentSize.x, contentSize.y, 0, 0, 0.3f);
		Container val2 = CreateContentHolder(val, contentSize);
		val2.CreateLayoutGroup((ModGuiType)0, (TextAnchor)1, 4f, new RectOffset(10, 10, 8, 8), true);
		DisableChildControl(((GUIElement)val2).rectTransform);
		int totalW = contentSize.x - 20;
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Target Navigation --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Target X:", (float)ModSettings<HoverLanderSettingsData>.settings.TargetX, -100000f, 100000f, wholeNumbers: true, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.TargetX = v;
			SafeSave();
		}, (float v) => v.ToString("F0"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Target Y:", (float)ModSettings<HoverLanderSettingsData>.settings.TargetY, -100000f, 100000f, wholeNumbers: true, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.TargetY = v;
			SafeSave();
		}, (float v) => v.ToString("F0"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Nav Gain:", ModSettings<HoverLanderSettingsData>.settings.NavGain, 0.1f, 10f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.NavGain = v;
			SafeSave();
		}, (float v) => v.ToString("F1"));
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Max Tilt (deg):", ModSettings<HoverLanderSettingsData>.settings.MaxNavTilt, 1f, 45f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.MaxNavTilt = v;
			SafeSave();
		}, (float v) => v.ToString("F0"));
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateNote(((GUIElement)val2).rectTransform, totalW, "Enable target navigation to fly");
		CreateNote(((GUIElement)val2).rectTransform, totalW, "toward target coords during hover.");
		return ((GUIElement)val).gameObject;
	}

	private static GameObject CreateModeSettingsPage(Transform parent)
	{
		Vector2Int contentSize = ConfigurationMenu.ContentSize;
		Box val = Builder.CreateBox(parent, contentSize.x, contentSize.y, 0, 0, 0.3f);
		Container val2 = CreateContentHolder(val, contentSize);
		val2.CreateLayoutGroup((ModGuiType)0, (TextAnchor)1, 4f, new RectOffset(10, 10, 8, 8), true);
		DisableChildControl(((GUIElement)val2).rectTransform);
		int totalW = contentSize.x - 20;
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Mode Options --");
		Button hoverBtn = null;
		hoverBtn = CreateToggleRow(((GUIElement)val2).rectTransform, totalW, "Hover Mode:", ModSettings<HoverLanderSettingsData>.settings.EnableHover, delegate
		{
			bool flag = !ModSettings<HoverLanderSettingsData>.settings.EnableHover;
			ModSettings<HoverLanderSettingsData>.settings.EnableHover = flag;
			if (hoverBtn != null)
			{
				hoverBtn.Text = (flag ? "ON" : "OFF");
			}
			SafeSave();
		});
		CreateNote(((GUIElement)val2).rectTransform, totalW, "ON=hover then land, OFF=direct land");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Return Guidance --");
		Button returnAlgorithmBtn = null;
		returnAlgorithmBtn = CreateToggleRow(((GUIElement)val2).rectTransform, totalW, "Formula RTLS:", ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm == 1, delegate
		{
			bool formula = ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm != 1;
			ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm = formula ? 1 : 0;
			if (returnAlgorithmBtn != null)
			{
				returnAlgorithmBtn.Text = formula ? "FORMULA" : "AERO";
			}
			SafeSave();
		});
		returnAlgorithmBtn.Text = ModSettings<HoverLanderSettingsData>.settings.ReturnGuidanceAlgorithm == 1 ? "FORMULA" : "AERO";
		CreateNote(((GUIElement)val2).rectTransform, totalW, "AERO=air drag impact; FORMULA=apoapsis dV");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Auto Landing Legs --");
		Button legsBtn = null;
		legsBtn = CreateToggleRow(((GUIElement)val2).rectTransform, totalW, "Deploy Legs:", ModSettings<HoverLanderSettingsData>.settings.DeployLegsOnLanding, delegate
		{
			bool flag = !ModSettings<HoverLanderSettingsData>.settings.DeployLegsOnLanding;
			ModSettings<HoverLanderSettingsData>.settings.DeployLegsOnLanding = flag;
			if (legsBtn != null)
			{
				legsBtn.Text = (flag ? "ON" : "OFF");
			}
			SafeSave();
		});
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Deploy Alt (m):", ModSettings<HoverLanderSettingsData>.settings.DeployLegsAtAltitude, 10f, 500f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.DeployLegsAtAltitude = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateNote(((GUIElement)val2).rectTransform, totalW, "Legs auto-deploy at set altitude");
		CreateNote(((GUIElement)val2).rectTransform, totalW, "Press G to toggle legs manually");
		CreateNote(((GUIElement)val2).rectTransform, totalW, "(Falcon 9 style landing)");
		return ((GUIElement)val).gameObject;
	}

	private static GameObject CreateAdvancedSettingsPage(Transform parent)
	{
		Vector2Int contentSize = ConfigurationMenu.ContentSize;
		Box val = Builder.CreateBox(parent, contentSize.x, contentSize.y, 0, 0, 0.3f);
		Container val2 = CreateContentHolder(val, contentSize);
		val2.CreateLayoutGroup((ModGuiType)0, (TextAnchor)1, 4f, new RectOffset(10, 10, 8, 8), true);
		DisableChildControl(((GUIElement)val2).rectTransform);
		int totalW = contentSize.x - 20;
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Runtime --");
		Button logBtn = null;
		logBtn = CreateToggleRow(((GUIElement)val2).rectTransform, totalW, "Runtime Log:", ModSettings<HoverLanderSettingsData>.settings.EnableRuntimeLog, delegate
		{
			bool enabled = !ModSettings<HoverLanderSettingsData>.settings.EnableRuntimeLog;
			ModSettings<HoverLanderSettingsData>.settings.EnableRuntimeLog = enabled;
			if (logBtn != null)
			{
				logBtn.Text = enabled ? "ON" : "OFF";
			}
			SafeSave();
		});
		CreateNote(((GUIElement)val2).rectTransform, totalW, "OFF keeps diagnostics in UI but silences console logs");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Constant Velocity --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Safe Speed (m/s):", ModSettings<HoverLanderSettingsData>.settings.ConstVelSafeSpeed, 1f, 20f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.ConstVelSafeSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F1") + " m/s");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "H Ref (m):", ModSettings<HoverLanderSettingsData>.settings.ConstVelHRef, 50f, 1000f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.ConstVelHRef = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Stepped Descent --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step1 Alt (m):", ModSettings<HoverLanderSettingsData>.settings.Step1Alt, 500f, 10000f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step1Alt = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step1 MaxV (m/s):", ModSettings<HoverLanderSettingsData>.settings.Step1MaxSpeed, 5f, 50f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step1MaxSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m/s");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step2 Alt (m):", ModSettings<HoverLanderSettingsData>.settings.Step2Alt, 100f, 3000f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step2Alt = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step2 MaxV (m/s):", ModSettings<HoverLanderSettingsData>.settings.Step2MaxSpeed, 3f, 30f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step2MaxSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m/s");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step3 Alt (m):", ModSettings<HoverLanderSettingsData>.settings.Step3Alt, 20f, 500f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step3Alt = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Step3 MaxV (m/s):", ModSettings<HoverLanderSettingsData>.settings.Step3MaxSpeed, 1f, 15f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.Step3MaxSpeed = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m/s");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateTitle(((GUIElement)val2).rectTransform, totalW, "-- Margin Suicide Burn --");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Margin Factor:", ModSettings<HoverLanderSettingsData>.settings.MarginBurnFactor, 1.2f, 3f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.MarginBurnFactor = v;
			SafeSave();
		}, (float v) => v.ToString("F1") + "x");
		CreateSliderRow(((GUIElement)val2).rectTransform, totalW, "Switch Alt (m):", ModSettings<HoverLanderSettingsData>.settings.MarginSwitchAlt, 10f, 200f, wholeNumbers: false, delegate(float v)
		{
			ModSettings<HoverLanderSettingsData>.settings.MarginSwitchAlt = v;
			SafeSave();
		}, (float v) => v.ToString("F0") + " m");
		CreateSep(((GUIElement)val2).rectTransform, totalW);
		CreateNote(((GUIElement)val2).rectTransform, totalW, "Mode selection is in the game UI");
		CreateNote(((GUIElement)val2).rectTransform, totalW, "Use < > arrows to cycle modes");
		return ((GUIElement)val).gameObject;
	}
}
