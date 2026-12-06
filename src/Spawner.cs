using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BoardGame.Elements;
using Entities.Monster;
using Entities.Player;
using EnvironmentElements;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem;
using Il2CppSystem.Collections.Generic;
using Items;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using User;
using _200_Dev.BoardGameLogic.Curse;
using _200_Dev.EndGame;
using _200_Dev.Entities;
using _200_Dev.Entities.Interfaces;
using _200_Dev.Entities.Player.Behaviours.Inventory;
using _200_Dev.EnvironmentElements.Furnitures;
using _200_Dev.GamePhysics;
using _200_Dev.Utility;

namespace InvokyrItemSpawner;

internal static class Spawner
{
	private const int VisibleRows = 18;

	private static readonly System.Collections.Generic.List<Entry> Entries = new System.Collections.Generic.List<Entry>();

	private static readonly System.Collections.Generic.List<Row> View = new System.Collections.Generic.List<Row>();

	private static readonly HashSet<string> Favorites = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

	private static readonly System.Collections.Generic.List<string> Recents = new System.Collections.Generic.List<string>();

	private static bool _memoryLoaded;

	private const int MaxRecents = 8;

	private static string _search = "";

	private static bool _blockedGameInput;

	private static bool _open;

	private static int _mode;

	private static int _selected;

	private static int _quantity = 1;

	private static string _status = "";

	private static float _statusUntil;

	private static float _nextRepeat;

	private static Key _toggleKey = Key.F6;

	private static bool _toggleKeyParsed;

	private static bool _guiFailed;

	private static float _nextHousekeeping = 20f;

	private static bool ShowAll => _mode == 1;

	private static bool Commands => _mode == 2;

	private static string FavoritesPath => Path.Combine(Paths.ConfigPath, "max.invokyr.itemspawner.favorites.txt");

	private static string RecentsPath => Path.Combine(Paths.ConfigPath, "max.invokyr.itemspawner.recents.txt");

	private static string NamesPath => Path.Combine(Paths.ConfigPath, "max.invokyr.itemspawner.names.txt");

	private static string ListPath => Path.Combine(Paths.ConfigPath, "max.invokyr.itemspawner.itemlist.txt");

	private static void Say(string text)
	{
		_status = text;
		_statusUntil = Time.unscaledTime + 4f;
		Plugin.Logger.LogInfo(text);
	}

	private static bool Pressed(KeyControl key)
	{
		return key?.wasPressedThisFrame ?? false;
	}

	private static bool Repeating(KeyControl key)
	{
		if (key == null)
		{
			return false;
		}
		if (key.wasPressedThisFrame)
		{
			_nextRepeat = Time.unscaledTime + 0.35f;
			return true;
		}
		if (key.isPressed && Time.unscaledTime >= _nextRepeat)
		{
			_nextRepeat = Time.unscaledTime + 0.06f;
			return true;
		}
		return false;
	}

	public static void Tick()
	{
		Housekeeping();
		Keyboard current = Keyboard.current;
		if (current == null)
		{
			return;
		}
		if (!_toggleKeyParsed)
		{
			_toggleKeyParsed = true;
			if (!System.Enum.TryParse<Key>(Plugin.ToggleKey.Value, ignoreCase: true, out _toggleKey) || _toggleKey == Key.None)
			{
				_toggleKey = Key.F6;
				Plugin.Logger.LogWarning("Unknown ToggleKey '" + Plugin.ToggleKey.Value + "', using F6.");
			}
		}
		if (Pressed(current[_toggleKey]))
		{
			_open = !_open;
			if (_open)
			{
				_search = "";
				Refresh();
			}
			else
			{
				ReleaseGameInput();
			}
		}
		if (!_open)
		{
			return;
		}
		if (Pressed(current.escapeKey))
		{
			_open = false;
			ReleaseGameInput();
			return;
		}
		BlockGameInput();
		if (Pressed(current.tabKey))
		{
			_mode = (_mode + 1) % 3;
			_search = "";
			Refresh();
		}
		ReadSearchKeys(current);
		if (Repeating(current.downArrowKey))
		{
			Step(1);
		}
		if (Repeating(current.upArrowKey))
		{
			Step(-1);
		}
		if (Pressed(current.pageDownKey))
		{
			Jump(10);
		}
		if (Pressed(current.pageUpKey))
		{
			Jump(-10);
		}
		if (Pressed(current.f7Key))
		{
			ToggleFavorite();
		}
		if (Pressed(current.rightArrowKey))
		{
			_quantity = System.Math.Min(10, _quantity + 1);
		}
		if (Pressed(current.leftArrowKey))
		{
			_quantity = System.Math.Max(1, _quantity - 1);
		}
		if (Pressed(current.enterKey) || Pressed(current.numpadEnterKey))
		{
			SpawnSelected();
		}
	}

	private static void BlockGameInput()
	{
		try
		{
			InputsManager instance = InputsManager._instance;
			if (!(instance == null))
			{
				InputActionMap currentActionMap = instance.currentActionMap;
				if (currentActionMap != null && currentActionMap.enabled)
				{
					currentActionMap.Disable();
					_blockedGameInput = true;
				}
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not pause game input: " + ex.Message);
		}
	}

	internal static void ReleaseGameInput()
	{
		if (!_blockedGameInput)
		{
			return;
		}
		_blockedGameInput = false;
		try
		{
			InputsManager instance = InputsManager._instance;
			if (!(instance == null))
			{
				InputActionMap currentActionMap = instance.currentActionMap;
				if (currentActionMap != null && !currentActionMap.enabled)
				{
					currentActionMap.Enable();
				}
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not resume game input: " + ex.Message);
		}
	}

	private static void ReadSearchKeys(Keyboard kb)
	{
		string search = _search;
		if (Pressed(kb.deleteKey))
		{
			_search = "";
		}
		if (_search.Length > 0 && Repeating(kb.backspaceKey))
		{
			_search = _search.Substring(0, _search.Length - 1);
		}
		if (_search.Length < 24)
		{
			for (Key key = Key.A; key <= Key.Z; key++)
			{
				if (Pressed(kb[key]))
				{
					_search += (char)(97 + (key - 15));
				}
			}
			for (Key key2 = Key.Digit1; key2 <= Key.Digit0; key2++)
			{
				if (Pressed(kb[key2]))
				{
					_search += (char)(48 + (int)(key2 - 41 + 1) % 10);
				}
			}
			for (Key key3 = Key.Numpad0; key3 <= Key.Numpad9; key3++)
			{
				if (Pressed(kb[key3]))
				{
					_search += (char)(48 + (key3 - 84));
				}
			}
			if (_search.Length > 0 && Pressed(kb.spaceKey))
			{
				_search += " ";
			}
		}
		if (_search != search)
		{
			ApplySearch();
		}
	}

	private static void LoadMemory()
	{
		if (_memoryLoaded)
		{
			return;
		}
		_memoryLoaded = true;
		try
		{
			string[] array;
			if (File.Exists(FavoritesPath))
			{
				array = File.ReadAllLines(FavoritesPath);
				foreach (string text in array)
				{
					if (text.Trim().Length > 0)
					{
						Favorites.Add(text.Trim());
					}
				}
			}
			if (!File.Exists(RecentsPath))
			{
				return;
			}
			array = File.ReadAllLines(RecentsPath);
			foreach (string text2 in array)
			{
				if (text2.Trim().Length > 0 && !Recents.Contains(text2.Trim()))
				{
					Recents.Add(text2.Trim());
				}
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not read favorites or recents: " + ex.Message);
		}
	}

	private static void SaveMemory()
	{
		try
		{
			System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>(Favorites);
			list.Sort(System.StringComparer.OrdinalIgnoreCase);
			File.WriteAllLines(FavoritesPath, list);
			File.WriteAllLines(RecentsPath, Recents);
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not save favorites or recents: " + ex.Message);
		}
	}

	private static void ToggleFavorite()
	{
		Entry entry = Selected();
		if (entry != null)
		{
			if (!Favorites.Remove(entry.Key))
			{
				Favorites.Add(entry.Key);
				Say("Added to favorites: " + entry.Label);
			}
			else
			{
				Say("Removed from favorites: " + entry.Label);
			}
			SaveMemory();
			ApplySearch();
		}
	}

	private static void Remember(Entry entry)
	{
		Recents.RemoveAll((string k) => string.Equals(k, entry.Key, System.StringComparison.OrdinalIgnoreCase));
		Recents.Insert(0, entry.Key);
		if (Recents.Count > 24)
		{
			Recents.RemoveRange(24, Recents.Count - 24);
		}
		SaveMemory();
		ApplySearch();
	}

	private static Entry Selected()
	{
		if (_selected < 0 || _selected >= View.Count)
		{
			return null;
		}
		return View[_selected].Entry;
	}

	private static void Step(int direction)
	{
		int count = View.Count;
		if (count == 0)
		{
			return;
		}
		int num = _selected;
		for (int i = 0; i < count; i++)
		{
			num = (num + direction + count) % count;
			if (View[num].Entry != null)
			{
				_selected = num;
				break;
			}
		}
	}

	private static void Jump(int amount)
	{
		if (View.Count != 0)
		{
			_selected = System.Math.Max(0, System.Math.Min(View.Count - 1, _selected + amount));
			SnapToEntry((amount > 0) ? 1 : (-1));
		}
	}

	private static void SnapToEntry(int preferred)
	{
		if (View.Count == 0)
		{
			_selected = 0;
			return;
		}
		_selected = System.Math.Max(0, System.Math.Min(View.Count - 1, _selected));
		if (View[_selected].Entry != null)
		{
			return;
		}
		for (int i = _selected; i >= 0 && i < View.Count; i += preferred)
		{
			if (View[i].Entry != null)
			{
				_selected = i;
				return;
			}
		}
		int num = _selected;
		while (num >= 0 && num < View.Count)
		{
			if (View[num].Entry != null)
			{
				_selected = num;
				break;
			}
			num -= preferred;
		}
	}

	private static bool Matches(Entry e, string[] words)
	{
		foreach (string value in words)
		{
			if (e.Label.IndexOf(value, System.StringComparison.OrdinalIgnoreCase) < 0 && e.Raw.IndexOf(value, System.StringComparison.OrdinalIgnoreCase) < 0)
			{
				return false;
			}
		}
		return true;
	}

	private static void ApplySearch()
	{
		LoadMemory();
		Row keep = ((_selected >= 0 && _selected < View.Count) ? View[_selected] : null);
		View.Clear();
		string[] array = _search.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
		if (array.Length != 0)
		{
			foreach (Entry entry in Entries)
			{
				if (Matches(entry, array))
				{
					View.Add(new Row
					{
						Entry = entry,
						Section = 0
					});
				}
			}
		}
		else
		{
			System.Collections.Generic.Dictionary<string, Entry> dictionary = new System.Collections.Generic.Dictionary<string, Entry>(System.StringComparer.OrdinalIgnoreCase);
			foreach (Entry entry2 in Entries)
			{
				dictionary[entry2.Key] = entry2;
			}
			System.Collections.Generic.List<Entry> list = new System.Collections.Generic.List<Entry>();
			foreach (Entry entry3 in Entries)
			{
				if (Favorites.Contains(entry3.Key))
				{
					list.Add(entry3);
				}
			}
			if (list.Count > 0)
			{
				View.Add(new Row
				{
					Header = "Favorites",
					Section = 1
				});
				foreach (Entry item in list)
				{
					View.Add(new Row
					{
						Entry = item,
						Section = 1
					});
				}
			}
			System.Collections.Generic.List<Entry> list2 = new System.Collections.Generic.List<Entry>();
			foreach (string recent in Recents)
			{
				if (list2.Count >= 8)
				{
					break;
				}
				if (dictionary.TryGetValue(recent, out var value))
				{
					list2.Add(value);
				}
			}
			if (list2.Count > 0)
			{
				View.Add(new Row
				{
					Header = "Recent",
					Section = 2
				});
				foreach (Entry item2 in list2)
				{
					View.Add(new Row
					{
						Entry = item2,
						Section = 2
					});
				}
			}
			if (View.Count > 0 && Entries.Count > 0)
			{
				View.Add(new Row
				{
					Header = (Commands ? "All commands" : "All items"),
					Section = 3
				});
			}
			foreach (Entry entry4 in Entries)
			{
				View.Add(new Row
				{
					Entry = entry4,
					Section = 3
				});
			}
		}
		int num = -1;
		if (keep != null && keep.Entry != null)
		{
			num = View.FindIndex((Row r) => r.Entry == keep.Entry && r.Section == keep.Section);
		}
		if (num >= 0)
		{
			_selected = num;
		}
		else if (keep == null || array.Length != 0 || keep.Section == 0)
		{
			_selected = 0;
		}
		SnapToEntry(1);
	}

	private static void Refresh()
	{
		Entries.Clear();
		if (Commands)
		{
			try
			{
				BuildCommands();
			}
			catch (System.Exception ex)
			{
				Plugin.Logger.LogError("Could not build the command list: " + ex);
			}
			ApplySearch();
			return;
		}
		try
		{
			HashSet<System.IntPtr> seen = new HashSet<System.IntPtr>();
			ItemManager instance = ItemManager.Instance;
			if (instance != null && instance.AvailableTools != null)
			{
				Il2CppSystem.Collections.Generic.List<SOTool> availableTools = instance.AvailableTools;
				for (int i = 0; i < availableTools.Count; i++)
				{
					Add(availableTools[i], seen);
				}
			}
			if (ShowAll)
			{
				Il2CppArrayBase<SOTool> il2CppArrayBase = Resources.FindObjectsOfTypeAll<SOTool>();
				for (int j = 0; j < il2CppArrayBase.Length; j++)
				{
					Add(il2CppArrayBase[j], seen);
				}
			}
			NameEntries();
			Entries.Sort((Entry a, Entry b) => string.Compare(a.Label, b.Label, System.StringComparison.OrdinalIgnoreCase));
			if (Entries.Count > 0)
			{
				WriteItemList();
			}
		}
		catch (System.Exception ex2)
		{
			Plugin.Logger.LogError("Could not read the item list: " + ex2);
		}
		ApplySearch();
		if (Entries.Count == 0)
		{
			Say("No items found yet. Load into a game first, then reopen.");
		}
	}

	private static System.Collections.Generic.List<PlayerEntity> AllPlayers()
	{
		System.Collections.Generic.List<PlayerEntity> list = new System.Collections.Generic.List<PlayerEntity>();
		Il2CppSystem.Collections.Generic.List<PlayerEntity> list2 = new Il2CppSystem.Collections.Generic.List<PlayerEntity>();
		EntityManager.GetAllPlayersNoAlloc(list2);
		for (int i = 0; i < list2.Count; i++)
		{
			PlayerEntity playerEntity = list2[i];
			if (playerEntity != null)
			{
				list.Add(playerEntity);
			}
		}
		return list;
	}

	private static string NameOf(PlayerEntity p, int index)
	{
		string text = null;
		try
		{
			text = p.PlayerNick;
		}
		catch
		{
		}
		if (!string.IsNullOrWhiteSpace(text))
		{
			return text.Trim();
		}
		return "Player " + (index + 1);
	}

	private static void AddCommand(string label, System.Action run, string id = null)
	{
		Entries.Add(new Entry
		{
			Label = label,
			Raw = "",
			Run = run,
			Id = id
		});
	}

	private static void BuildCommands()
	{
		AddCommand("Add 100 coins", delegate
		{
			AddCoins(100);
		});
		AddCommand("Add 1,000 coins", delegate
		{
			AddCoins(1000);
		});
		AddCommand("Add 10,000 coins", delegate
		{
			AddCoins(10000);
		});
		AddCommand("Enable Last Chance Clock (one free retry)", EnableClock);
		AddCommand("Keep Last Chance Clock on: " + (Plugin.KeepClockOn.Value ? "ON" : "OFF"), ToggleKeepClock, "cmd:keep-clock");
		foreach (string item in Backups.Slots())
		{
			string name = item;
			System.Collections.Generic.List<string> list = Backups.Good(name, 3);
			for (int num = 0; num < list.Count; num++)
			{
				string file = list[num];
				AddCommand("Restore save: " + name + "  (" + ((num == 0) ? "newest backup, " : "older backup, ") + Backups.When(file) + ")", delegate
				{
					Say(Backups.Restore(name, file));
				}, "cmd:restore:" + name + ":" + num);
			}
		}
		AddCommand("Score multiplier x2", delegate
		{
			SetMultiplier(2f);
		});
		AddCommand("Score multiplier x3", delegate
		{
			SetMultiplier(3f);
		});
		AddCommand("Score multiplier x5", delegate
		{
			SetMultiplier(5f);
		});
		AddCommand("Score multiplier x1 (normal)", delegate
		{
			SetMultiplier(1f);
		});
		AddCommand("Send all idols to the game room", SendIdolsHome);
		AddCommand("Remove all monsters", delegate
		{
			ClearMonsters(kill: false);
		});
		AddCommand("Kill all monsters", delegate
		{
			ClearMonsters(kill: true);
		});
		AddCommand("Freeze all monsters", delegate
		{
			FreezeMonsters(freeze: true);
		});
		AddCommand("Unfreeze all monsters", delegate
		{
			FreezeMonsters(freeze: false);
		});
		AddCommand("Clear hazards (poison fog, blizzard, thunderstorm, lava)", ClearHazards);
		AddCommand("Clear curses for everyone", delegate
		{
			ClearCurses(AllPlayers(), "everyone", all: true);
		});
		AddCommand("Make everyone invincible for 60 seconds", delegate
		{
			Protect(AllPlayers(), "everyone");
		});
		AddCommand("Teleport everyone to the end room", delegate
		{
			TeleportToRoom(AllPlayers(), endRoom: true, "everyone");
		});
		AddCommand("Teleport everyone to spawn", delegate
		{
			TeleportToRoom(AllPlayers(), endRoom: false, "everyone");
		});
		AddCommand("Add inventory slot for everyone", delegate
		{
			AddSlot(AllPlayers(), "everyone");
		});
		AddCommand("Max all upgrades for everyone", delegate
		{
			GiveUpgrades(AllPlayers(), null, toMax: true, "everyone");
		});
		try
		{
			CharacterUpgradesManager instance = CharacterUpgradesManager.Instance;
			if (instance != null && instance._upgrades != null)
			{
				Il2CppSystem.Collections.Generic.List<CharacterUpgrade> upgrades = instance._upgrades;
				for (int num2 = 0; num2 < upgrades.Count; num2++)
				{
					CharacterUpgrade upgrade = upgrades[num2];
					if (!(upgrade == null))
					{
						string text = UpgradeName(upgrade);
						AddCommand("Upgrade everyone: " + text + " (+1 level)", delegate
						{
							GiveUpgrades(AllPlayers(), upgrade, toMax: false, "everyone");
						}, "cmd:upgrade:" + upgrade.UID);
					}
				}
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not list upgrades: " + ex.Message);
		}
		System.Collections.Generic.List<PlayerEntity> list2;
		try
		{
			list2 = AllPlayers();
		}
		catch
		{
			list2 = new System.Collections.Generic.List<PlayerEntity>();
		}
		if (list2.Count == 0)
		{
			return;
		}
		PlayerEntity playerEntity = null;
		System.Collections.Generic.Dictionary<System.IntPtr, string> dictionary = new System.Collections.Generic.Dictionary<System.IntPtr, string>();
		HashSet<string> hashSet = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
		for (int num3 = 0; num3 < list2.Count; num3++)
		{
			PlayerEntity playerEntity2 = list2[num3];
			if (playerEntity2.isLocalPlayer)
			{
				playerEntity = playerEntity2;
			}
			string text2 = NameOf(playerEntity2, num3);
			if (!hashSet.Add(text2))
			{
				text2 = text2 + " #" + (num3 + 1);
				hashSet.Add(text2);
			}
			dictionary[playerEntity2.Pointer] = text2;
		}
		PlayerEntity host = playerEntity;
		if (playerEntity != null)
		{
			PlayerEntity self = playerEntity;
			AddCommand("Bring everyone to me", delegate
			{
				Rally(self, "you", Except(self));
			});
			AddCommand("Heal me", delegate
			{
				Heal(new System.Collections.Generic.List<PlayerEntity> { self }, "you");
			});
			AddCommand("Revive me", delegate
			{
				Revive(new System.Collections.Generic.List<PlayerEntity> { self }, self, "you");
			});
			AddCommand("Make me invincible for 60 seconds", delegate
			{
				Protect(new System.Collections.Generic.List<PlayerEntity> { self }, "you");
			});
			AddCommand("Clear curses for me", delegate
			{
				ClearCurses(new System.Collections.Generic.List<PlayerEntity> { self }, "you", all: false);
			});
			AddCommand("Teleport me to the end room", delegate
			{
				TeleportToRoom(new System.Collections.Generic.List<PlayerEntity> { self }, endRoom: true, "you");
			});
			AddCommand("Teleport me to spawn", delegate
			{
				TeleportToRoom(new System.Collections.Generic.List<PlayerEntity> { self }, endRoom: false, "you");
			});
			AddCommand("Add inventory slot for me", delegate
			{
				AddSlot(new System.Collections.Generic.List<PlayerEntity> { self }, "you");
			});
			AddCommand("Max all upgrades for me", delegate
			{
				GiveUpgrades(new System.Collections.Generic.List<PlayerEntity> { self }, null, toMax: true, "you");
			});
		}
		AddCommand("Heal everyone", delegate
		{
			Heal(AllPlayers(), "everyone");
		});
		AddCommand("Revive everyone", delegate
		{
			Revive(AllPlayers(), host, "everyone");
		});
		foreach (PlayerEntity item2 in list2)
		{
			if (playerEntity != null && item2.Pointer == playerEntity.Pointer)
			{
				continue;
			}
			PlayerEntity other = item2;
			string name2 = dictionary[item2.Pointer];
			if (playerEntity != null)
			{
				PlayerEntity self2 = playerEntity;
				AddCommand("Bring " + name2 + " to me", delegate
				{
					Rally(self2, "you", new System.Collections.Generic.List<PlayerEntity> { other });
				});
				AddCommand("Go to " + name2, delegate
				{
					Rally(other, name2, new System.Collections.Generic.List<PlayerEntity> { self2 });
				});
			}
			AddCommand("Send everyone to " + name2, delegate
			{
				Rally(other, name2, Except(other));
			});
			AddCommand("Heal " + name2, delegate
			{
				Heal(new System.Collections.Generic.List<PlayerEntity> { other }, name2);
			});
			AddCommand("Revive " + name2, delegate
			{
				Revive(new System.Collections.Generic.List<PlayerEntity> { other }, host, name2);
			});
			AddCommand("Make " + name2 + " invincible for 60 seconds", delegate
			{
				Protect(new System.Collections.Generic.List<PlayerEntity> { other }, name2);
			});
			AddCommand("Clear curses for " + name2, delegate
			{
				ClearCurses(new System.Collections.Generic.List<PlayerEntity> { other }, name2, all: false);
			});
			AddCommand("Add inventory slot for " + name2, delegate
			{
				AddSlot(new System.Collections.Generic.List<PlayerEntity> { other }, name2);
			});
			AddCommand("Max all upgrades for " + name2, delegate
			{
				GiveUpgrades(new System.Collections.Generic.List<PlayerEntity> { other }, null, toMax: true, name2);
			});
		}
	}

	private static bool HostOnly(string what)
	{
		if (NetworkServer.active)
		{
			return true;
		}
		Say("Only the host can " + what + ".");
		return false;
	}

	private static System.Collections.Generic.List<MonsterEntity> LivingMonsters(EntityManager manager)
	{
		System.Collections.Generic.List<MonsterEntity> list = new System.Collections.Generic.List<MonsterEntity>();
		Il2CppSystem.Collections.Generic.List<MonsterEntity> all = manager.SrvGetAllMonsters();
		if (all == null)
		{
			return list;
		}
		for (int i = 0; i < all.Count; i++)
		{
			MonsterEntity monster = all[i];
			if (monster == null)
			{
				continue;
			}
			bool dead = false;
			try
			{
				dead = monster.SrvIsDead;
			}
			catch
			{
			}
			if (!dead)
			{
				list.Add(monster);
			}
		}
		return list;
	}

	private static void ClearMonsters(bool kill)
	{
		if (!HostOnly(kill ? "kill monsters" : "remove monsters"))
		{
			return;
		}
		EntityManager manager = EntityManager.Instance;
		if (manager == null)
		{
			Say("No monsters here. Start or load a game first.");
			return;
		}
		int count = LivingMonsters(manager).Count;
		if (count == 0)
		{
			Say("No monsters to " + (kill ? "kill" : "remove") + ".");
			return;
		}
		if (kill)
		{
			PlayerEntity killer = null;
			foreach (PlayerEntity player in AllPlayers())
			{
				if (player.isLocalPlayer)
				{
					killer = player;
				}
			}
			manager.SrvKillAllMonsters(killer);
		}
		else
		{
			manager.SrvRemoveAllMonsters();
		}
		Say((kill ? "Killed " : "Removed ") + count + ((count == 1) ? " monster." : " monsters."));
	}

	private static void FreezeMonsters(bool freeze)
	{
		if (!HostOnly(freeze ? "freeze monsters" : "unfreeze monsters"))
		{
			return;
		}
		EntityManager manager = EntityManager.Instance;
		if (manager == null)
		{
			Say("No monsters here. Start or load a game first.");
			return;
		}
		int done = 0;
		int failed = 0;
		foreach (MonsterEntity monster in LivingMonsters(manager))
		{
			try
			{
				if (freeze)
				{
					monster.SrvFreeze();
				}
				else
				{
					monster.SrvUnFreeze();
				}
				done++;
			}
			catch (System.Exception ex)
			{
				failed++;
				Plugin.Logger.LogWarning("Could not " + (freeze ? "freeze" : "unfreeze") + " a monster: " + ex.Message);
			}
		}
		string text = ((done == 0) ? ("No monsters to " + (freeze ? "freeze" : "unfreeze")) : ((freeze ? "Froze " : "Unfroze ") + done + ((done == 1) ? " monster" : " monsters")));
		if (failed > 0)
		{
			text = text + " (" + failed + " failed, see the log)";
		}
		Say(text + ".");
	}

	private static void ClearHazards()
	{
		if (!HostOnly("clear hazards"))
		{
			return;
		}
		System.Collections.Generic.List<string> cleared = new System.Collections.Generic.List<string>();
		System.Collections.Generic.List<string> failed = new System.Collections.Generic.List<string>();
		TryHazard("poison fog", cleared, failed, delegate
		{
			LocalPoisonFogManager fog = LocalPoisonFogManager.Instance;
			if (fog == null)
			{
				return false;
			}
			fog.SrvClearAllPoisonRooms();
			return true;
		});
		TryHazard("blizzard", cleared, failed, delegate
		{
			BlizzardManager blizzard = BlizzardManager.Instance;
			if (blizzard == null || !blizzard.isActive)
			{
				return false;
			}
			blizzard.SrvEndBlizzard();
			return true;
		});
		TryHazard("thunderstorm", cleared, failed, delegate
		{
			ThunderstormManager storm = ThunderstormManager.Instance;
			if (storm == null || !storm.isActive)
			{
				return false;
			}
			storm.SrvEndThunderstorm();
			return true;
		});
		TryHazard("lava", cleared, failed, delegate
		{
			LavaFloorManager lava = LavaFloorManager.Instance;
			if (lava == null)
			{
				return false;
			}
			lava.SrvEndBehaviour();
			return true;
		});
		string text = ((cleared.Count == 0) ? "No hazards to clear" : ("Cleared: " + string.Join(", ", cleared)));
		if (failed.Count > 0)
		{
			text = text + ". Failed: " + string.Join(", ", failed) + " (see the log)";
		}
		Say(text + ".");
	}

	private static void TryHazard(string name, System.Collections.Generic.List<string> cleared, System.Collections.Generic.List<string> failed, System.Func<bool> run)
	{
		try
		{
			if (run())
			{
				cleared.Add(name);
			}
		}
		catch (System.Exception ex)
		{
			failed.Add(name);
			Plugin.Logger.LogWarning("Could not clear " + name + ": " + ex.Message);
		}
	}

	private static void ClearCurses(System.Collections.Generic.List<PlayerEntity> targets, string who, bool all)
	{
		if (!HostOnly("clear curses"))
		{
			return;
		}
		int done = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			EntityAlterationController controller = target.GetComponentInChildren<EntityAlterationController>();
			if (controller == null)
			{
				continue;
			}
			controller.SrvClearAllAlterations();
			done++;
		}
		if (all)
		{
			try
			{
				CurseManager curses = UnityEngine.Object.FindObjectOfType<CurseManager>();
				if (curses != null)
				{
					curses.SrvClearAllCursesApplied();
				}
			}
			catch (System.Exception ex)
			{
				Plugin.Logger.LogWarning("Could not clear the curse list: " + ex.Message);
			}
		}
		Say((done == 0) ? "Nobody to clear curses for." : ("Cleared curses for " + ((targets.Count == 1) ? who : (done + ((done == 1) ? " player" : " players"))) + "."));
	}

	private static void Protect(System.Collections.Generic.List<PlayerEntity> targets, string who)
	{
		if (!HostOnly("make players invincible"))
		{
			return;
		}
		int done = 0;
		int dead = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			if (!IsLiving(target))
			{
				dead++;
				continue;
			}
			target.SrvSetSpawnProtection(60f);
			done++;
		}
		string text = ((done == 0) ? "Nobody to protect" : (((targets.Count == 1) ? Capital(who) : (done + ((done == 1) ? " player" : " players"))) + (((targets.Count == 1 && who != "you") || done == 1 && targets.Count != 1) ? " is" : " are") + " invincible for 60 seconds"));
		if (dead > 0)
		{
			text = text + " (" + dead + " dead, skipped)";
		}
		Say(text + ".");
	}

	private static void SetMultiplier(float value)
	{
		if (HostOnly("change the score multiplier"))
		{
			RoundEndManager instance = RoundEndManager.Instance;
			if (instance == null)
			{
				Say("No round here. Start or load a game first.");
				return;
			}
			instance.SrvSetScoreMultiplier(value);
			Say("Score multiplier set to x" + value.ToString("0.#") + ".");
		}
	}

	private static void SendIdolsHome()
	{
		if (HostOnly("move idols"))
		{
			ItemDropManager.TeleportIdolsToGameRoom();
			Say("Sent all idols to the game room.");
		}
	}

	private static void TeleportToRoom(System.Collections.Generic.List<PlayerEntity> targets, bool endRoom, string who)
	{
		if (!HostOnly("teleport players"))
		{
			return;
		}
		int num = 0;
		int num2 = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			if (!IsLiving(target))
			{
				num2++;
				continue;
			}
			try
			{
				NetworkedRope.SrvBreakRopesOn(target, forceBreak: true);
			}
			catch
			{
			}
			if (endRoom)
			{
				target.UserCode_CmdRequestTeleportToEndRoom();
			}
			else
			{
				target.UserCode_CmdRequestTeleportToSpawnPoint();
			}
			num++;
		}
		string text = (endRoom ? "the end room" : "spawn");
		string text2 = ((num == 0) ? ("Nobody to send to " + text) : ("Sent " + ((targets.Count == 1) ? who : (num + ((num == 1) ? " player" : " players"))) + " to " + text));
		if (num2 > 0)
		{
			text2 = text2 + " (" + num2 + " dead, skipped)";
		}
		Say(text2 + ".");
	}

	private static void AddSlot(System.Collections.Generic.List<PlayerEntity> targets, string who)
	{
		if (!HostOnly("add inventory slots"))
		{
			return;
		}
		int num = 0;
		int num2 = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			InventoryNew inventoryNew = target.InventoryNew;
			if (!(inventoryNew == null))
			{
				if (inventoryNew.Capacity >= 6)
				{
					num2++;
				}
				else if (inventoryNew.SrvAddSlot() >= 0)
				{
					num++;
				}
			}
		}
		string text = ((num == 0) ? "No slot added" : ("Added a slot for " + ((targets.Count == 1) ? who : (num + ((num == 1) ? " player" : " players")))));
		if (num2 > 0)
		{
			text = text + " (" + num2 + " already at 6)";
		}
		Say(text + ".");
	}

	private static string UpgradeName(CharacterUpgrade upgrade)
	{
		string text = null;
		try
		{
			text = upgrade.Alias;
		}
		catch
		{
		}
		if (string.IsNullOrWhiteSpace(text))
		{
			try
			{
				text = upgrade.name;
			}
			catch
			{
			}
		}
		return Friendly(text ?? "Upgrade");
	}

	private static void GiveUpgrades(System.Collections.Generic.List<PlayerEntity> targets, CharacterUpgrade upgrade, bool toMax, string who)
	{
		if (!HostOnly("give upgrades"))
		{
			return;
		}
		CharacterUpgradesManager instance = CharacterUpgradesManager.Instance;
		if (instance == null || instance._upgrades == null)
		{
			Say("No upgrades here. Start or load a game first.");
			return;
		}
		System.Collections.Generic.List<CharacterUpgrade> list = new System.Collections.Generic.List<CharacterUpgrade>();
		if (upgrade != null)
		{
			list.Add(upgrade);
		}
		else
		{
			Il2CppSystem.Collections.Generic.List<CharacterUpgrade> upgrades = instance._upgrades;
			for (int i = 0; i < upgrades.Count; i++)
			{
				if (upgrades[i] != null)
				{
					list.Add(upgrades[i]);
				}
			}
		}
		int num = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			UserInstancesManager.EPlayerCharacter playerCharacter = target.PlayerCharacter;
			foreach (CharacterUpgrade item in list)
			{
				int uID = item.UID;
				int num2 = System.Math.Max(1, item.MaxLevel);
				for (int j = 0; j < 25; j++)
				{
					if (instance.GetUpgradeLevel(playerCharacter, uID) >= num2)
					{
						break;
					}
					if (!instance.SrvAddUpgradeToPlayerCharacter(playerCharacter, uID))
					{
						break;
					}
					num++;
					if (!toMax)
					{
						break;
					}
				}
			}
		}
		string text = ((upgrade != null) ? UpgradeName(upgrade) : "upgrades");
		Say((num == 0) ? (Capital(who) + ((who == "you") ? " already have" : ((who == "everyone") ? " already has" : " already has")) + " max " + text + ".") : ("Gave " + who + " " + num + ((num == 1) ? " level" : " levels") + " of " + text + "."));
	}

	private static void AddCoins(int amount)
	{
		if (!NetworkServer.active)
		{
			Say("Only the host can add coins.");
			return;
		}
		Bank instance = NetworkSingleton<Bank>.instance;
		if (instance == null)
		{
			Say("No bank here. Start or load a game first.");
			return;
		}
		instance.SrvAddToTotalScore(amount);
		int num = -1;
		try
		{
			num = instance.GetCurrentTotalScore();
		}
		catch
		{
		}
		Say("Added " + amount + " coins." + ((num >= 0) ? (" Total: " + num + ".") : ""));
	}

	private static bool ArmClock(out string problem)
	{
		problem = null;
		if (!NetworkServer.active)
		{
			problem = "Only the host can enable the clock.";
			return false;
		}
		GameRoomFurnituresManager instance = GameRoomFurnituresManager.Instance;
		if (instance == null)
		{
			problem = "No game room here. Start or load a game first.";
			return false;
		}
		if (instance.IsFurnitureActive(EGameRoomFurniture.OLD_CLOCK))
		{
			return false;
		}
		instance.SrvAddFurniture(EGameRoomFurniture.OLD_CLOCK);
		return true;
	}

	private static void EnableClock()
	{
		string problem;
		bool flag = ArmClock(out problem);
		if (problem != null)
		{
			Say(problem);
			return;
		}
		bool flag2 = false;
		try
		{
			flag2 = Save.IsCustomSession;
		}
		catch
		{
		}
		string text = (flag2 ? " Note: the game ignores it in custom sessions." : "");
		Say((flag ? "Last Chance Clock enabled." : "Last Chance Clock is already active.") + text);
	}

	private static void ToggleKeepClock()
	{
		Plugin.KeepClockOn.Value = !Plugin.KeepClockOn.Value;
		if (Plugin.KeepClockOn.Value)
		{
			ArmClock(out var _);
		}
		Refresh();
		Say("Keep Last Chance Clock on: " + (Plugin.KeepClockOn.Value ? "ON. It re-arms itself after every use." : "OFF."));
	}

	internal static void Housekeeping()
	{
		if (Time.unscaledTime < _nextHousekeeping)
		{
			return;
		}
		_nextHousekeeping = Time.unscaledTime + 5f;
		if (Plugin.BackupSaves.Value)
		{
			try
			{
				Backups.Sweep();
			}
			catch (System.Exception ex)
			{
				Plugin.Logger.LogWarning("Save backup failed: " + ex.Message);
			}
		}
		if (!Plugin.KeepClockOn.Value)
		{
			return;
		}
		try
		{
			if (NetworkServer.active && ArmClock(out var _))
			{
				Plugin.Logger.LogInfo("Last Chance Clock re-armed.");
			}
		}
		catch (System.Exception ex2)
		{
			Plugin.Logger.LogWarning("Could not re-arm the clock: " + ex2.Message);
		}
	}

	private static bool IsLiving(PlayerEntity p)
	{
		try
		{
			return SOFaceResultGather.IsLiving(p);
		}
		catch
		{
			return true;
		}
	}

	private static void Heal(System.Collections.Generic.List<PlayerEntity> targets, string who)
	{
		if (!NetworkServer.active)
		{
			Say("Only the host can heal players.");
			return;
		}
		int num = 0;
		int num2 = 0;
		foreach (PlayerEntity target in targets)
		{
			if (!(target == null))
			{
				if (!IsLiving(target))
				{
					num2++;
					continue;
				}
				target.SrvRecieveFullHeal(target, IDamageDealer.EHealingSource.ITEM);
				num++;
			}
		}
		string text = ((num == 0) ? "Nobody to heal" : ("Healed " + ((targets.Count == 1) ? who : (num + ((num == 1) ? " player" : " players")))));
		if (num2 > 0)
		{
			text = text + " (" + num2 + " dead, use Revive)";
		}
		Say(text + ".");
	}

	private static void Revive(System.Collections.Generic.List<PlayerEntity> targets, PlayerEntity host, string who)
	{
		if (!NetworkServer.active)
		{
			Say("Only the host can revive players.");
			return;
		}
		bool flag = host != null && IsLiving(host);
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (PlayerEntity target in targets)
		{
			if (target == null)
			{
				continue;
			}
			if (IsLiving(target))
			{
				num2++;
				continue;
			}
			Vector3 value = target.transform.position;
			if (flag)
			{
				Vector3 position = host.transform.position;
				float x = (float)num3 * ((float)System.Math.PI * 2f / 5f);
				Vector3 vector = new Vector3(MathF.Cos(x), 0f, MathF.Sin(x));
				value = (Physics.Raycast(position + Vector3.up, vector, 1.3f) ? position : (position + vector * 0.9f));
				num3++;
			}
			int num4 = 0;
			try
			{
				num4 = target.MaxHealthSync;
			}
			catch
			{
			}
			if (num4 <= 0)
			{
				num4 = 1;
			}
			target.SrvResurrect(new Il2CppSystem.Nullable<Vector3>(value), new Il2CppSystem.Nullable<int>(num4), flag ? host : null);
			num++;
		}
		string text = ((num != 0) ? ("Revived " + ((targets.Count == 1) ? who : (num + ((num == 1) ? " player" : " players")))) : ((targets.Count == 1) ? (Capital(who) + ((who == "you") ? " are" : " is") + " not dead") : "Nobody is dead"));
		Say(text + ".");
	}

	private static string Capital(string s)
	{
		if (!string.IsNullOrEmpty(s))
		{
			return char.ToUpperInvariant(s[0]) + s.Substring(1);
		}
		return s;
	}

	private static System.Collections.Generic.List<PlayerEntity> Except(PlayerEntity skip)
	{
		System.Collections.Generic.List<PlayerEntity> list = AllPlayers();
		list.RemoveAll((PlayerEntity p) => p.Pointer == skip.Pointer);
		return list;
	}

	private static void Rally(PlayerEntity target, string targetName, System.Collections.Generic.List<PlayerEntity> movers)
	{
		if (!NetworkServer.active)
		{
			Say("Only the host can move players.");
			return;
		}
		if (target == null)
		{
			Refresh();
			Say("That player is gone. List refreshed.");
			return;
		}
		ShrinkManager instance = ShrinkManager.Instance;
		if (instance == null)
		{
			Say("Teleporting is not available here. Start or load a game first.");
			return;
		}
		Vector3 position = target.transform.position;
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = System.Math.Max(1, movers.Count);
		foreach (PlayerEntity mover in movers)
		{
			if (mover == null)
			{
				continue;
			}
			if (!IsLiving(mover))
			{
				num2++;
				continue;
			}
			float x = (float)num3 * ((float)System.Math.PI * 2f / (float)num4);
			Vector3 vector = new Vector3(MathF.Cos(x), 0f, MathF.Sin(x));
			Vector3 to = position + vector * 0.9f;
			if (Physics.Raycast(position + Vector3.up, vector, 1.3f))
			{
				to = position;
			}
			num3++;
			try
			{
				NetworkedRope.SrvBreakRopesOn(mover, forceBreak: true);
			}
			catch
			{
			}
			instance.RpcTeleportPlayerEffect(mover, to);
			num++;
		}
		string text = ((num == 0) ? ("Nobody to move to " + targetName) : ("Moved " + num + ((num == 1) ? " player" : " players") + " to " + targetName));
		if (num2 > 0)
		{
			text = text + " (" + num2 + " dead, skipped)";
		}
		Say(text + ".");
	}

	private static void Add(SOTool tool, HashSet<System.IntPtr> seen)
	{
		if (tool == null || tool.prefab == null || !seen.Add(tool.Pointer))
		{
			return;
		}
		string text = tool.name ?? "?";
		string text2 = null;
		try
		{
			if (tool.elementNameTerm != null)
			{
				text2 = tool.elementNameTerm.ToString();
			}
		}
		catch
		{
		}
		if (string.IsNullOrWhiteSpace(text2) || text2 == text)
		{
			text2 = null;
		}
		string hold = "";
		try
		{
			hold = tool.holdSlot.ToString();
		}
		catch
		{
		}
		Entries.Add(new Entry
		{
			Tool = tool,
			Raw = text,
			Official = text2?.Trim(),
			Hold = hold
		});
	}

	internal static string Friendly(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return "?";
		}
		string text = raw.Trim();
		bool flag = true;
		string[] array;
		while (flag)
		{
			flag = false;
			array = new string[7] { "Data-", "Data_", "Data ", "SO_", "SO-", "Tool_", "Tool-" };
			foreach (string text2 in array)
			{
				if (text.Length > text2.Length && text.StartsWith(text2, System.StringComparison.OrdinalIgnoreCase))
				{
					text = text.Substring(text2.Length);
					flag = true;
				}
			}
		}
		System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
		array = text.Split(new char[4] { '-', '_', ' ', '.' }, System.StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = Regex.Replace(array[i], "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ").Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
			foreach (string text3 in array2)
			{
				list.Add(char.IsLower(text3[0]) ? (char.ToUpperInvariant(text3[0]) + text3.Substring(1)) : text3);
			}
		}
		if (list.Count == 0)
		{
			return raw;
		}
		string text4 = null;
		int num = 0;
		string text5 = list[0].ToLowerInvariant();
		switch (text5)
		{
		case "treasure":
		case "idol":
			text4 = "Idol";
			num = 1;
			break;
		case "dice":
		case "die":
			text4 = "Die";
			num = 1;
			break;
		case "cheat":
			if (list.Count > 1 && list[1].ToLowerInvariant() == "card")
			{
				text4 = "Cheat Card";
				num = 2;
				break;
			}
			goto default;
		default:
			if (text5 == "key" && list.Count > 1)
			{
				text4 = "Key";
				num = 1;
			}
			break;
		}
		if (text4 == null)
		{
			return string.Join(" ", list);
		}
		System.Collections.Generic.List<string> range = list.GetRange(num, list.Count - num);
		if (range.Count == 0)
		{
			return text4;
		}
		int result;
		bool flag2 = range.TrueForAll((string w) => int.TryParse(w, out result));
		return text4 + ": " + string.Join(flag2 ? ", " : " ", range);
	}

	private static System.Collections.Generic.Dictionary<string, string> LoadCustomNames()
	{
		System.Collections.Generic.Dictionary<string, string> dictionary = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
		try
		{
			if (!File.Exists(NamesPath))
			{
				File.WriteAllText(NamesPath, "# Item Spawner custom names. One per line, internal name on the left:\n#   Data-Guitar = Guitar\n# Internal names are listed in " + Path.GetFileName(ListPath) + " next to this file.\n# Changes apply the next time you open the spawner.\n");
				return dictionary;
			}
			string[] array = File.ReadAllLines(NamesPath);
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (text.Length == 0 || text[0] == '#')
				{
					continue;
				}
				int num = text.IndexOf('=');
				if (num > 0)
				{
					string text2 = text.Substring(0, num).Trim();
					string text3 = text.Substring(num + 1).Trim();
					if (text2.Length > 0 && text3.Length > 0)
					{
						dictionary[text2] = text3;
					}
				}
			}
		}
		catch (System.Exception ex)
		{
			Plugin.Logger.LogWarning("Could not read custom names: " + ex.Message);
		}
		return dictionary;
	}

	private static void NameEntries()
	{
		System.Collections.Generic.Dictionary<string, string> dictionary = LoadCustomNames();
		System.Collections.Generic.Dictionary<string, int> dictionary2 = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
		foreach (Entry entry in Entries)
		{
			if (entry.Official != null)
			{
				dictionary2.TryGetValue(entry.Official, out var value);
				dictionary2[entry.Official] = value + 1;
			}
		}
		System.Collections.Generic.Dictionary<string, int> dictionary3 = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
		foreach (Entry entry2 in Entries)
		{
			string value2;
			string key = (entry2.Label = ((!dictionary.TryGetValue(entry2.Raw, out value2)) ? ((entry2.Official == null || dictionary2[entry2.Official] != 1) ? Friendly(entry2.Raw) : entry2.Official) : value2));
			dictionary3.TryGetValue(key, out var value3);
			dictionary3[key] = value3 + 1;
		}
		foreach (Entry entry3 in Entries)
		{
			if (dictionary3[entry3.Label] > 1)
			{
				entry3.Label = entry3.Label + "  [" + entry3.Raw + "]";
			}
		}
		foreach (Entry entry4 in Entries)
		{
			if (entry4.Hold == "TwoHanded")
			{
				entry4.Label += "  (two-handed, no slot)";
			}
		}
	}

	private static void WriteItemList()
	{
		try
		{
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("# Items the spawner can see right now (" + (ShowAll ? "everything loaded" : "standard items") + ").");
			stringBuilder.AppendLine("# internal name = name shown in the menu");
			foreach (Entry entry in Entries)
			{
				stringBuilder.AppendLine(entry.Raw + " = " + entry.Label + "    # hold: " + entry.Hold);
			}
			File.WriteAllText(ListPath, stringBuilder.ToString());
		}
		catch
		{
		}
	}

	private static void SpawnSelected()
	{
		Entry entry = Selected();
		if (entry == null)
		{
			return;
		}
		if (entry.Run != null)
		{
			try
			{
				entry.Run();
				Remember(entry);
				return;
			}
			catch (System.Exception data)
			{
				Say("Command failed: " + entry.Label + " (details in BepInEx/LogOutput.log)");
				Plugin.Logger.LogError(data);
				return;
			}
		}
		try
		{
			if (!NetworkServer.active)
			{
				Say("Only the host can spawn items.");
				return;
			}
			ItemDropManager instance = NetworkSingleton<ItemDropManager>.instance;
			if (instance == null)
			{
				Say("Not in a run yet. Start or load a game first.");
				return;
			}
			if (entry.Tool == null)
			{
				Refresh();
				Say("Item list was stale, refreshed. Try again.");
				return;
			}
			Camera main = Camera.main;
			if (main == null)
			{
				Say("No player camera found.");
				return;
			}
			Transform transform = main.transform;
			Vector3 position = transform.position;
			Vector3 vector = transform.forward;
			vector.y = 0f;
			if (vector.sqrMagnitude < 0.01f)
			{
				vector = transform.up;
			}
			vector = vector.normalized;
			Vector3 vector2 = Vector3.Cross(Vector3.up, vector);
			float num = Mathf.Clamp(Plugin.SpawnDistance.Value, 0.3f, 5f);
			if (Physics.Raycast(position, vector, num + 0.3f))
			{
				num = 0.35f;
			}
			int num2 = 0;
			for (int i = 0; i < _quantity; i++)
			{
				float num3 = ((float)i - (float)(_quantity - 1) / 2f) * 0.3f;
				Vector3 vector3 = position + vector * num + vector2 * num3 + Vector3.down * 0.3f;
				Il2CppSystem.Nullable<Quaternion> rotation = new Il2CppSystem.Nullable<Quaternion>(Quaternion.identity);
				if (instance.SrvSpawnToolOnGround(entry.Tool, vector3, rotation) != null)
				{
					num2++;
				}
				else if (SpawnRaw(entry.Tool, vector3))
				{
					num2++;
				}
			}
			if (num2 > 0)
			{
				Plugin.Logger.LogInfo("Spawned internal item " + entry.Raw + " (hold: " + entry.Hold + ")");
				Remember(entry);
			}
			Say((num2 > 0) ? ("Spawned " + num2 + " x " + entry.Label) : ("The game refused to spawn " + entry.Label + "."));
		}
		catch (System.Exception data2)
		{
			Say("Spawn failed: " + entry.Label + " (details in BepInEx/LogOutput.log)");
			Plugin.Logger.LogError(data2);
		}
	}

	private static bool SpawnRaw(SOTool tool, Vector3 pos)
	{
		GameObject gameObject = UnityEngine.Object.Instantiate(tool.prefab, pos, Quaternion.identity);
		if (gameObject == null)
		{
			return false;
		}
		if (gameObject.GetComponent<NetworkIdentity>() == null)
		{
			UnityEngine.Object.Destroy(gameObject);
			Plugin.Logger.LogWarning(tool.name + " has no network identity on its prefab, so it cannot be spawned for everyone.");
			return false;
		}
		NetworkServer.Spawn(gameObject);
		Plugin.Logger.LogInfo(tool.name + " spawned through the direct path.");
		return true;
	}

	public static void Draw()
	{
		if (_guiFailed)
		{
			return;
		}
		bool flag = Time.unscaledTime < _statusUntil;
		if (!_open && !flag)
		{
			return;
		}
		try
		{
			float num = Mathf.Clamp((float)Screen.height / 800f, 1f, 3f);
			Matrix4x4 matrix = GUI.matrix;
			GUI.matrix = Matrix4x4.Scale(new Vector3(num, num, 1f));
			float num2 = 16f;
			if (!_open)
			{
				GUI.Box(new Rect(16f, num2, 430f, 31f), "");
				GUI.Label(new Rect(26f, num2 + 6f, 410f, 19f), _status);
				GUI.matrix = matrix;
				return;
			}
			int num3 = System.Math.Min(18, System.Math.Max(1, View.Count));
			float height = 19f * (float)(num3 + 6) + 24f;
			GUI.Box(new Rect(16f, num2, 430f, height), "");
			GUI.Box(new Rect(16f, num2, 430f, height), "");
			num2 += 8f;
			GUI.Label(new Rect(26f, num2, 410f, 19f), Commands ? "Host Menu   [commands]" : ("Item Spawner   " + (ShowAll ? "[everything loaded]" : "[standard items]") + "   amount x" + _quantity));
			num2 += 19f;
			GUI.Label(new Rect(26f, num2, 410f, 19f), Commands ? "Type to search   Up/Down pick   Enter run" : "Type to search   Up/Down pick   Left/Right amount   Enter spawn");
			num2 += 19f;
			GUI.Label(new Rect(26f, num2, 410f, 19f), "F7 favorite   Tab switch list   Backspace/Delete erase   " + _toggleKey.ToString() + "/Esc close");
			num2 += 21f;
			bool flag2 = (int)(Time.unscaledTime * 2f) % 2 == 0;
			Color color = GUI.color;
			GUI.color = Color.cyan;
			GUI.Label(new Rect(26f, num2, 410f, 19f), "Search: " + _search + (flag2 ? "_" : ""));
			GUI.color = color;
			num2 += 21f;
			if (View.Count == 0)
			{
				GUI.Label(new Rect(26f, num2, 410f, 19f), (Entries.Count == 0) ? "Nothing here yet. Load into a game, then reopen." : "No matches. Backspace or Delete to widen.");
				num2 += 19f;
			}
			else
			{
				int num4 = Mathf.Clamp(_selected - num3 / 2, 0, System.Math.Max(0, View.Count - num3));
				int num5 = 0;
				for (int i = num4; i < num4 + num3 && i < View.Count; i++)
				{
					Row row = View[i];
					if (row.Entry == null)
					{
						GUI.color = Color.cyan;
						GUI.Label(new Rect(26f, num2, 410f, 19f), "--- " + row.Header + " ---");
					}
					else
					{
						bool flag3 = i == _selected;
						bool flag4 = Favorites.Contains(row.Entry.Key);
						GUI.color = (flag3 ? Color.yellow : color);
						GUI.Label(new Rect(26f, num2, 410f, 19f), (flag3 ? "> " : "   ") + (flag4 ? "* " : "") + row.Entry.Label);
					}
					num2 += 19f;
				}
				GUI.color = color;
				num2 += 4f;
				foreach (Row item in View)
				{
					if (item.Entry != null && item.Section != 1 && item.Section != 2)
					{
						num5++;
					}
				}
				GUI.Label(new Rect(26f, num2, 410f, 19f), num5 + ((num5 == 1) ? " match" : ((_search.Length > 0) ? " matches" : " total")) + ((num5 != Entries.Count) ? ("   (of " + Entries.Count + ")") : ""));
				num2 += 19f;
			}
			if (flag)
			{
				GUI.Label(new Rect(26f, num2, 410f, 19f), _status);
			}
			GUI.matrix = matrix;
		}
		catch (System.Exception ex)
		{
			_guiFailed = true;
			Plugin.Logger.LogError("On-screen menu could not be drawn, turning it off. Keys still work; results go to the log. " + ex);
		}
	}
}
