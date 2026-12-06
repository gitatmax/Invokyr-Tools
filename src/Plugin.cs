using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace InvokyrItemSpawner;

[BepInPlugin("max.invokyr.itemspawner", "Item Spawner", "1.8.0")]
public sealed class Plugin : BasePlugin
{
	public const string Id = "max.invokyr.itemspawner";

	public const string Version = "1.8.0";

	internal static ManualLogSource Logger;

	internal static ConfigEntry<string> ToggleKey;

	internal static ConfigEntry<float> SpawnDistance;

	internal static ConfigEntry<bool> KeepClockOn;

	internal static ConfigEntry<bool> BackupSaves;

	internal static ConfigEntry<int> BackupsPerSlot;

	public override void Load()
	{
		Logger = base.Log;
		ToggleKey = base.Config.Bind("General", "ToggleKey", "F6", "Key that opens and closes the spawner. Use Unity Input System key names: F1-F12, Insert, Home, End, Delete, Backquote.");
		SpawnDistance = base.Config.Bind("General", "SpawnDistance", 1.2f, "How far in front of you items appear, in meters.");
		KeepClockOn = base.Config.Bind("Safety", "KeepLastChanceClockOn", defaultValue: false, "Host only. Re-arms the Last Chance Clock whenever it is missing, so a team wipe reloads the last save instead of ending the run.");
		BackupSaves = base.Config.Bind("Safety", "BackupSaves", defaultValue: true, "Copies each save to Documents/InvokyrBackups whenever the game writes it, as long as it still contains a run.");
		BackupsPerSlot = base.Config.Bind("Safety", "BackupsPerSlot", 40, "How many backups to keep for each save slot.");
		AddComponent<SpawnerBehaviour>();
		base.Log.LogInfo("Item Spawner 1.8.0 loaded. Press " + ToggleKey.Value + " in a game you are hosting.");
	}
}
