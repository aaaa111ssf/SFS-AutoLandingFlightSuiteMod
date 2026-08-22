using System;
using HarmonyLib;
using HoverLanderMod.Patches;
using HoverLanderMod.Settings;
using HoverLanderMod.UI;
using ModLoader;
using ModLoader.Helpers;
using UITools;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HoverLanderMod;

public class Main : Mod
{
    private Harmony _harmony;
    private GameObject _manager;
    private HoverLanderSettings _settings;

    public override string ModNameID => "AutoLandingFlightSuite";
    public override string DisplayName => "Auto-landing Flight Suite";
    public override string Author => "A Future star";
    public override string MinimumGameVersionNecessary => "1.6.00.18";
    public override string ModVersion => "beta0.3";
    public override string Description => "Auto-landing Flight Suite with early lateral RTLS braking and economical velocity-envelope recovery.";
    public override string IconLink => "";

    public override void Early_Load()
    {
        _harmony = new Harmony("AutoLandingFlightSuite");
        _harmony.PatchAll();
        _settings = new HoverLanderSettings(ModFolder);
        _settings.Initialize();
    }

    public override void Load()
    {
        _manager = new GameObject("AutoLandingFlightSuiteManager");
        _manager.AddComponent<AutopilotManager>();
        Object.DontDestroyOnLoad(_manager);

        HoverLanderSettingsMenu.Register();
        SceneHelper.OnWorldSceneLoaded += OnWorldSceneLoaded;
        SceneHelper.OnWorldSceneUnloaded += OnWorldSceneUnloaded;
        if (ModSettings<HoverLanderSettingsData>.settings.EnableRuntimeLog)
        {
            Debug.Log("[Auto-landing Flight Suite] Mod loaded successfully (beta0.3).");
        }
    }

    private void OnWorldSceneLoaded(Scene scene)
    {
        HoverLanderUI.Create();
        HoverLanderUI.Show();
    }

    private void OnWorldSceneUnloaded(Scene scene)
    {
        HoverLanderUI.Hide();
        if (AutopilotManager.Main != null)
        {
            AutopilotManager.Main.Deactivate();
        }
    }
}
