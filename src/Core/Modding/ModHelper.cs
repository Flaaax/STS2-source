using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.Modding;

/// <summary>
/// Some helper methods for modding.
/// </summary>
/// <summary>
/// Game data that mods would otherwise read from files. Everything returned is a copy, so changing it does not change
/// the game's state.
/// </summary>
/// <remarks>
/// Most of this is reachable elsewhere in the game (<see cref="T:MegaCrit.Sts2.Core.Saves.SaveManager" />, <see cref="T:MegaCrit.Sts2.Core.Modding.ModManager" />,
/// <see cref="T:MegaCrit.Sts2.Core.Debug.ReleaseInfoManager" />), but mods read the files instead. The Workshop review allows these calls and
/// rejects those file reads, so don't rename or remove them.
/// </remarks>
public static class ModHelper
{
	private class ModPoolContent
	{
		public bool isFrozen;

		public List<Type>? modelsToAdd;
	}

	private class ModRunHookSubscriber
	{
		public required string id;

		public required RunHookSubscriptionDelegate del;
	}

	private class ModCombatHookSubscriber
	{
		public required string id;

		public required CombatHookSubscriptionDelegate del;
	}

	private static readonly Dictionary<Type, ModPoolContent> _moddedContentForPools = new Dictionary<Type, ModPoolContent>();

	private static readonly List<ModRunHookSubscriber> _runHookSubscribers = new List<ModRunHookSubscriber>();

	private static readonly List<ModCombatHookSubscriber> _combatHookSubscribers = new List<ModCombatHookSubscriber>();

	private const string _defaultLogPath = "user://logs/godot.log";

	private const string _gamePathPrefix = "res://";

	private const int _maxGameListDepth = 32;

	private const long _maxLogTextBytes = 8388608L;

	private static readonly char[] _pathSeparators = new char[2] { '/', '\\' };

	private static string? _logPath;

	/// <summary>
	/// Called by mods to add their models to a pool.
	/// Throws if the pool has already concatenated models to that pool (i.e. the mod was too late in calling this method).
	/// </summary>
	/// <typeparam name="TPoolType">The pool type to add to.</typeparam>
	/// <typeparam name="TModelType">The model to add to the pool.</typeparam>
	public static void AddModelToPool<TPoolType, TModelType>() where TPoolType : AbstractModel, IPoolModel where TModelType : AbstractModel
	{
		AddModelToPool(typeof(TPoolType), typeof(TModelType));
	}

	public static void AddModelToPool(Type poolType, Type modelType)
	{
		if (!_moddedContentForPools.TryGetValue(poolType, out ModPoolContent value))
		{
			value = new ModPoolContent
			{
				modelsToAdd = new List<Type>()
			};
			_moddedContentForPools.Add(poolType, value);
		}
		if (value.isFrozen)
		{
			throw new InvalidOperationException($"Tried to add model {modelType} to pool {poolType}, but it's too late! You must add content before the game is initialized.");
		}
		value.modelsToAdd.Add(modelType);
	}

	/// <summary>
	/// Called by a pool when it is ready to add modded content to its pool of content.
	/// </summary>
	/// <param name="poolModel">The pool that is consuming the content.</param>
	/// <param name="pool">The current pool of content.</param>
	/// <typeparam name="TModelType">The model type of the content that should have been added by mods.</typeparam>
	/// <returns>A new pool with all modded content concatenated to pool.</returns>
	public static IEnumerable<TModelType> ConcatModelsFromMods<TModelType>(IPoolModel poolModel, IEnumerable<TModelType> pool) where TModelType : AbstractModel
	{
		Type type = poolModel.GetType();
		if (!_moddedContentForPools.TryGetValue(type, out ModPoolContent value))
		{
			value = new ModPoolContent();
			_moddedContentForPools.Add(type, value);
		}
		value.isFrozen = true;
		if (value.modelsToAdd == null)
		{
			return pool;
		}
		IEnumerable<TModelType> second = value.modelsToAdd.Select((Type t) => ModelDb.GetById<TModelType>(ModelDb.GetId(t)));
		return pool.Concat(second);
	}

	/// <summary>
	/// Called by mods when they wish to provide custom model types to a RunState when IterateHookListeners is called.
	/// </summary>
	/// <param name="id">An ID to identify the subscription. Usually the name of the mod.</param>
	/// <param name="del">The delegate provided by the mod, which returns the models to iterate over.</param>
	public static void SubscribeForRunStateHooks(string id, RunHookSubscriptionDelegate del)
	{
		if (_runHookSubscribers.Any((ModRunHookSubscriber s) => s.id == id))
		{
			Log.Error("Tried to subscribe for RunState hooks with id " + id + ", but it's already been used! Ignoring subscription");
			return;
		}
		_runHookSubscribers.Add(new ModRunHookSubscriber
		{
			id = id,
			del = del
		});
		_runHookSubscribers.Sort((ModRunHookSubscriber x, ModRunHookSubscriber y) => string.CompareOrdinal(x.id, y.id));
	}

	/// <summary>
	/// Called by mods when they wish to provide custom model types to a CombatState when IterateHookListeners is called.
	/// </summary>
	/// <param name="id">An ID to identify the subscription. Usually the name of the mod.</param>
	/// <param name="del">The delegate provided by the mod, which returns the models to iterate over.</param>
	public static void SubscribeForCombatStateHooks(string id, CombatHookSubscriptionDelegate del)
	{
		if (_combatHookSubscribers.Any((ModCombatHookSubscriber s) => s.id == id))
		{
			Log.Error("Tried to subscribe for CombatState hooks with id " + id + ", but it's already been used! Ignoring subscription");
			return;
		}
		_combatHookSubscribers.Add(new ModCombatHookSubscriber
		{
			id = id,
			del = del
		});
		_combatHookSubscribers.Sort((ModCombatHookSubscriber x, ModCombatHookSubscriber y) => string.CompareOrdinal(x.id, y.id));
	}

	/// <summary>
	/// Opens an https link in the Steam overlay, or in the default browser when the overlay is off or Steam isn't
	/// running. Only https addresses with an ASCII host are opened (use the xn-- form for other hosts), and a raw
	/// [ or ] or a second # must be percent-encoded. Anything else is not opened.
	/// Patching this method isn't allowed on the Workshop.
	/// </summary>
	/// <param name="url">The address to open, for example "https://steamcommunity.com/app/2868840/workshop/".</param>
	/// <returns>False if the link was refused or the OS reported that it couldn't open it, so the mod can show the
	/// address instead. True otherwise. The Steam overlay and macOS don't report failures, so there it's always true
	/// for a link that passes the check.</returns>
	public static bool OpenLink(string url)
	{
		return PlatformUtil.TryOpenUrl(url);
	}

	/// <summary>
	/// Called by RunState when it is iterating hook listeners, so that custom mod AbstractModel types have hooks called
	/// on them.
	/// </summary>
	/// <param name="runState">The RunState which is iterating hook listeners.</param>
	/// <returns>All the model types from all subscribing mods who wish to receive hooks.</returns>
	public static IEnumerable<AbstractModel> IterateAllRunStateSubscribers(RunState runState)
	{
		foreach (ModRunHookSubscriber runHookSubscriber in _runHookSubscribers)
		{
			IEnumerable<AbstractModel> enumerable = runHookSubscriber.del(runState);
			if (enumerable == null)
			{
				continue;
			}
			foreach (AbstractModel item in enumerable)
			{
				if (item != null)
				{
					yield return item;
				}
			}
		}
	}

	/// <summary>
	/// Called by CombatState when it is iterating hook listeners, so that custom mod AbstractModel types have hooks
	/// called on them.
	/// </summary>
	/// <param name="combatState">The CombatState which is iterating hook listeners.</param>
	/// <returns>All the model types from all subscribing mods who wish to receive hooks.</returns>
	public static IEnumerable<AbstractModel> IterateAllCombatStateSubscribers(CombatState combatState)
	{
		foreach (ModCombatHookSubscriber combatHookSubscriber in _combatHookSubscribers)
		{
			IEnumerable<AbstractModel> enumerable = combatHookSubscriber.del(combatState);
			if (enumerable == null)
			{
				continue;
			}
			foreach (AbstractModel item in enumerable)
			{
				if (item != null)
				{
					yield return item;
				}
			}
		}
	}

	/// <summary>
	/// Returns a copy of the current profile's progress, in the same shape as the progress save file.
	/// The copy is made on every call, so don't call this every frame.
	/// </summary>
	/// <returns>The progress, or null before the game has loaded the player's profile. That happens after mod
	/// initializers run, so a mod calling this from its initializer gets null.</returns>
	public static SerializableProgress? GetProgress()
	{
		if (!SaveManager.Instance.IsProfileInitialized)
		{
			return null;
		}
		string json = JsonSerializationUtility.ToJson(SaveManager.Instance.Progress.ToSerializable());
		return JsonSerializer.Deserialize(json, JsonSerializationUtility.GetTypeInfo<SerializableProgress>());
	}

	/// <summary>
	/// Returns the names of the current profile's run history entries, such as "1733000000.run".
	/// Pass one to <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.LoadRunHistory(System.String)" /> to read it.
	/// </summary>
	/// <returns>The names, or an empty list before the game has loaded the player's profile. That happens after mod
	/// initializers run, so don't call this from one.</returns>
	public static IReadOnlyList<string> GetRunHistoryNames()
	{
		if (!SaveManager.Instance.IsProfileInitialized)
		{
			return Array.Empty<string>();
		}
		return (from name in SaveManager.Instance.GetAllRunHistoryNames()
			where name.IndexOfAny(_pathSeparators) < 0
			select name).ToList().AsReadOnly();
	}

	/// <summary>
	/// Reads one run history entry from disk. Each call returns a new object.
	/// If the file only loads after the game repairs its JSON, the game keeps the original next to it as a
	/// ".pre-repair" file, the same as when the run history screen opens it.
	/// </summary>
	/// <param name="name">One of the names returned by <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.GetRunHistoryNames" />.</param>
	/// <returns>The run history, or null if the entry could not be read.</returns>
	/// <exception cref="T:System.ArgumentException"><paramref name="name" /> is not one of the names returned by
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.GetRunHistoryNames" />. Before the game has loaded the player's profile no name is listed, so this
	/// always throws then.</exception>
	public static RunHistory? LoadRunHistory(string name)
	{
		ArgumentNullException.ThrowIfNull(name, "name");
		if (!GetRunHistoryNames().Contains<string>(name, StringComparer.Ordinal))
		{
			throw new ArgumentException($"'{name}' is not a run history name. Use one returned by {"GetRunHistoryNames"}.", "name");
		}
		ReadSaveResult<RunHistory> readSaveResult = SaveManager.Instance.LoadRunHistory(name);
		if (!readSaveResult.Success)
		{
			return null;
		}
		return readSaveResult.SaveData;
	}

	/// <summary>
	/// Returns the game version, such as "v0.114.0", or null if the build has no release info (e.g. in the editor).
	/// Parse it with <see cref="M:MegaCrit.Sts2.Core.Debug.SemanticVersion.TryFromString(System.String,MegaCrit.Sts2.Core.Debug.SemanticVersion@)" /> to compare versions.
	/// </summary>
	public static string? GetGameVersion()
	{
		return ReleaseInfoManager.Instance.ReleaseInfo?.Version;
	}

	/// <summary>
	/// Returns the mods the game loaded, in load order.
	/// A mod calling this from its initializer only sees the mods loaded before it, not itself or any after it.
	/// </summary>
	public static IReadOnlyList<LoadedModInfo> GetLoadedMods()
	{
		return (from mod in ModManager.GetLoadedMods()
			where mod.manifest?.id != null
			select new LoadedModInfo(mod.manifest.id, mod.manifest.name, mod.manifest.version, mod.modSource)).ToList().AsReadOnly();
	}

	/// <summary>
	/// Returns the text of the current game log, sanitized the same way as logs in a feedback report: the user data
	/// directory, the home directory and Steam IDs are replaced. Only the last 8 MB are returned: a longer log is cut at
	/// a line start, and the text then begins with a "[...truncated, showing last ~8 MB...]" line.
	/// </summary>
	/// <returns>The log text, or null if the log could not be read.</returns>
	public static string? GetLogText()
	{
		if (_logPath == null)
		{
			Log.Warn("Could not read the game log for a mod: its path was not recorded at startup");
			return null;
		}
		try
		{
			using FileStream stream = new FileStream(_logPath, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite);
			return LogSanitizer.Sanitize(GetLogsConsoleCmd.ReadTailText(stream, 8388608L));
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			Log.Warn("Could not read the game log for a mod: " + ex.Message);
			return null;
		}
	}

	/// <summary>
	/// Reads a file under `res://`, such as "res://localization/eng/cards.json", from the game's pck or a loaded
	/// mod's pck. `/` separates subfolders. The path must start with `res://`, and each segment after it must not be
	/// empty, `.` or `..`, end with a dot or a space, contain a control character or one of &lt; &gt; : " \ | ? *, or
	/// be a Windows device name such as `CON`. Returns null if the path is refused or no pck has the file; a loose
	/// file on disk is not read, even in the game's folder. An imported resource, such as a texture, is stored
	/// converted, so load those through <see cref="T:Godot.ResourceLoader" />.
	/// </summary>
	public static byte[]? ReadGameBytes(string path)
	{
		if (!CheckGamePath(path, "read") || !IsInGamePacks(path))
		{
			return null;
		}
		byte[] fileAsBytes = Godot.FileAccess.GetFileAsBytes(path);
		Error openError = Godot.FileAccess.GetOpenError();
		if (openError == Error.Ok)
		{
			return fileAsBytes;
		}
		RefuseGamePath("read", path, openError.ToString());
		return null;
	}

	/// <summary>
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.ReadGameBytes(System.String)" /> as UTF-8 text.
	/// </summary>
	public static string? ReadGameText(string path)
	{
		byte[] array = ReadGameBytes(path);
		if (array == null)
		{
			return null;
		}
		ReadOnlySpan<byte> readOnlySpan = array;
		if (readOnlySpan.StartsWith(Encoding.UTF8.Preamble))
		{
			int length = Encoding.UTF8.Preamble.Length;
			readOnlySpan = readOnlySpan.Slice(length, readOnlySpan.Length - length);
		}
		return Encoding.UTF8.GetString(readOnlySpan);
	}

	/// <summary>
	/// Whether <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.ReadGameBytes(System.String)" /> would find the file.
	/// </summary>
	public static bool GameFileExists(string path)
	{
		if (CheckGamePath(path, "check"))
		{
			return IsInGamePacks(path);
		}
		return false;
	}

	/// <summary>
	/// Every file in a folder under `res://` and its subfolders, as names relative to it with `/` between segments,
	/// sorted. <paramref name="folder" /> follows the same rules as a path for <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.ReadGameBytes(System.String)" />, and
	/// "res://" alone lists the whole game. In an exported pck this lists the stored files, so `.import` and `.remap`
	/// entries show up instead of the resources they stand for.
	/// </summary>
	/// <returns>The names, or an empty list if the folder is refused or doesn't exist.</returns>
	public static IReadOnlyList<string> ListGameFolder(string folder)
	{
		List<string> list = new List<string>();
		if (folder != "res://" && !CheckGamePath(folder, "list"))
		{
			return list;
		}
		ListGameFolderRecursive(folder, "", 0, list);
		list.Sort(StringComparer.Ordinal);
		return list.AsReadOnly();
	}

	private static void ListGameFolderRecursive(string dir, string prefix, int depth, List<string> names)
	{
		if (depth > 32)
		{
			return;
		}
		using DirAccess dirAccess = DirAccess.Open(dir);
		if (dirAccess == null)
		{
			return;
		}
		string[] files = dirAccess.GetFiles();
		foreach (string text in files)
		{
			if (ModStorageRules.CheckShippedName(prefix + text) == null)
			{
				names.Add(prefix + text);
			}
		}
		string[] directories = dirAccess.GetDirectories();
		foreach (string text2 in directories)
		{
			if (ModStorageRules.CheckShippedName(prefix + text2) == null)
			{
				string dir2 = ((dir == "res://") ? (dir + text2) : (dir + "/" + text2));
				ListGameFolderRecursive(dir2, prefix + text2 + "/", depth + 1, names);
			}
		}
	}

	internal static bool IsInGamePacks(string path)
	{
		using DirAccess dirAccess = DirAccess.Open("res://");
		return dirAccess?.FileExists(path) ?? false;
	}

	/// <summary>
	/// Checks a path for the res:// calls above and logs a refusal. In the editor and tests res:// is the project
	/// folder, and the segment rules keep reads inside it: `res://../x` would read next to it.
	/// </summary>
	private static bool CheckGamePath(string? path, string action)
	{
		object obj;
		if (path != null && path.StartsWith("res://", StringComparison.Ordinal))
		{
			int length = "res://".Length;
			obj = ModStorageRules.CheckShippedName(path.Substring(length, path.Length - length));
		}
		else
		{
			obj = "the path doesn't start with res://";
		}
		string text = (string)obj;
		if (text == null)
		{
			return true;
		}
		RefuseGamePath(action, path, text);
		return false;
	}

	private static void RefuseGamePath(string action, string? path, string reason)
	{
		Log.Warn($"ModHelper: refused to {action} '{path}': {reason}");
	}

	/// <summary>
	/// Records the path of the log file Godot opened at startup, for <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.GetLogText" />. Called by
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModManager.Initialize(MegaCrit.Sts2.Core.Modding.IModManagerFileIo,MegaCrit.Sts2.Core.Modding.ModSettings,MegaCrit.Sts2.Core.Debug.SemanticVersion)" /> before it loads any mod. Later calls keep the first path.
	/// </summary>
	internal static void RecordLogPath()
	{
		if (_logPath == null)
		{
			_logPath = ProjectSettings.GlobalizePath(ProjectSettings.GetSetting("debug/file_logging/log_path", "user://logs/godot.log").AsString());
		}
	}
}
