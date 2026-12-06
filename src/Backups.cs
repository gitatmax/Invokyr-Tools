using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using _200_Dev.Utility;

namespace InvokyrItemSpawner;

internal static class Backups
{
	private static readonly Dictionary<string, long> Seen = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

	private static string _savesDir;

	private static string SavesDir
	{
		get
		{
			if (_savesDir == null)
			{
				string text = null;
				try
				{
					text = Application.persistentDataPath;
				}
				catch
				{
				}
				if (string.IsNullOrEmpty(text))
				{
					text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Ludogram", "Invokyr");
				}
				_savesDir = Path.Combine(text, "saves");
			}
			return _savesDir;
		}
	}

	private static string BackupDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "InvokyrBackups");

	private static bool HasRun(string path)
	{
		try
		{
			return Save.HasRunEntry(path);
		}
		catch
		{
			return true;
		}
	}

	public static void Sweep()
	{
		if (!Directory.Exists(SavesDir))
		{
			return;
		}
		string[] files = Directory.GetFiles(SavesDir, "*.sav");
		foreach (string text in files)
		{
			FileInfo fileInfo = new FileInfo(text);
			if (fileInfo.Length == 0L || (DateTime.UtcNow - fileInfo.LastWriteTimeUtc).TotalSeconds < 2.0)
			{
				continue;
			}
			long ticks = fileInfo.LastWriteTimeUtc.Ticks;
			if (Seen.TryGetValue(fileInfo.Name, out var value) && value == ticks)
			{
				continue;
			}
			Seen[fileInfo.Name] = ticks;
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileInfo.Name);
			string text2 = Path.Combine(BackupDir, fileNameWithoutExtension);
			string text3 = Path.Combine(text2, fileInfo.LastWriteTime.ToString("yyyy-MM-dd_HH-mm-ss") + ".sav");
			if (!File.Exists(text3))
			{
				if (!HasRun(text))
				{
					Plugin.Logger.LogInfo("Save '" + fileNameWithoutExtension + "' no longer contains a run, not backing it up. Earlier backups are kept.");
					continue;
				}
				Directory.CreateDirectory(text2);
				File.Copy(text, text3, overwrite: false);
				Plugin.Logger.LogInfo("Backed up save '" + fileNameWithoutExtension + "'.");
				Trim(text2);
			}
		}
	}

	private static void Trim(string dir)
	{
		string[] files = Directory.GetFiles(dir, "*.sav");
		Array.Sort(files, (IComparer<string>?)StringComparer.OrdinalIgnoreCase);
		int num = Math.Max(5, Plugin.BackupsPerSlot.Value);
		for (int i = 0; i < files.Length - num; i++)
		{
			try
			{
				File.Delete(files[i]);
			}
			catch
			{
			}
		}
	}

	public static List<string> Slots()
	{
		List<string> list = new List<string>();
		try
		{
			if (Directory.Exists(BackupDir))
			{
				string[] directories = Directory.GetDirectories(BackupDir);
				foreach (string path in directories)
				{
					list.Add(Path.GetFileName(path));
				}
			}
			list.Sort(StringComparer.OrdinalIgnoreCase);
		}
		catch
		{
		}
		return list;
	}

	public static List<string> Good(string slot, int max)
	{
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(BackupDir, slot);
			if (!Directory.Exists(path))
			{
				return list;
			}
			string[] files = Directory.GetFiles(path, "*.sav");
			Array.Sort(files, (IComparer<string>?)StringComparer.OrdinalIgnoreCase);
			int num = files.Length - 1;
			while (num >= 0 && num >= files.Length - 15 && list.Count < max)
			{
				if (new FileInfo(files[num]).Length > 0 && HasRun(files[num]))
				{
					list.Add(files[num]);
				}
				num--;
			}
		}
		catch
		{
		}
		return list;
	}

	public static string When(string file)
	{
		try
		{
			DateTime lastWriteTime = File.GetLastWriteTime(file);
			return (lastWriteTime.Date == DateTime.Today) ? lastWriteTime.ToString("h:mm tt") : lastWriteTime.ToString("MMM d, h:mm tt");
		}
		catch
		{
			return "unknown time";
		}
	}

	public static string Restore(string slot, string source)
	{
		try
		{
			if (source == null || !File.Exists(source))
			{
				return "That backup is gone. Reopen the menu to refresh.";
			}
			Directory.CreateDirectory(SavesDir);
			string text = Path.Combine(SavesDir, slot + ".sav");
			if (File.Exists(text))
			{
				string destFileName = Path.Combine(BackupDir, slot, "replaced_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".bak");
				try
				{
					File.Copy(text, destFileName, overwrite: true);
				}
				catch
				{
				}
			}
			File.Copy(source, text, overwrite: true);
			File.SetLastWriteTime(text, DateTime.Now);
			Seen[slot + ".sav"] = new FileInfo(text).LastWriteTimeUtc.Ticks;
			Plugin.Logger.LogInfo("Restored '" + slot + "' from " + Path.GetFileName(source));
			return "Restored " + slot + ". Load it from the main menu.";
		}
		catch (Exception data)
		{
			Plugin.Logger.LogError(data);
			return "Restore failed for " + slot + " (details in BepInEx/LogOutput.log).";
		}
	}
}
