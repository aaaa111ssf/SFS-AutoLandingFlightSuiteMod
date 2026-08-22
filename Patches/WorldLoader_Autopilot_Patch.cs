using System;
using HarmonyLib;
using SFS.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HoverLanderMod.Patches;

[HarmonyPatch(typeof(WorldLoader), "UpdateLoading", new Type[] { typeof(Location) })]
internal class WorldLoader_Autopilot_Patch
{
	[HarmonyPrefix]
	private static bool Prefix(WorldLoader __instance)
	{
		foreach (Rocket activeRocket in AutopilotManager.ActiveRockets)
		{
			if ((Object)(object)activeRocket != (Object)null && (Object)(object)activeRocket.physics != (Object)null && (Object)(object)activeRocket.physics.loader == (Object)(object)__instance)
			{
				return false;
			}
		}
		return true;
	}
}
