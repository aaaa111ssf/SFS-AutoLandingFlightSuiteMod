using System;
using SFS.IO;
using SFS.Parsers.Json;
using UITools;

namespace HoverLanderMod.Settings;

public class HoverLanderSettings : ModSettings<HoverLanderSettingsData>
{
	private FilePath _settingsFile;

	public static HoverLanderSettings Instance { get; private set; }

	protected override FilePath SettingsFile => _settingsFile;

	public HoverLanderSettings(string modFolder)
	{
		FolderPath val = new FolderPath(modFolder);
		_settingsFile = val.ExtendToFile("HoverLanderConfig.json");
		Instance = this;
	}

	protected override void RegisterOnVariableChange(Action onChange)
	{
	}

	public void PublicSave()
	{
		string text = JsonWrapper.ToJson((object)ModSettings<HoverLanderSettingsData>.settings, true);
		SettingsFile.WriteText(text);
	}
}
