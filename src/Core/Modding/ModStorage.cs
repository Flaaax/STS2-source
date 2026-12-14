using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Godot;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Saves;

namespace MegaCrit.Sts2.Core.Modding;

/// <summary>
/// Where a mod keeps its settings and save data, and how it reads its own shipped files, without handling paths.
/// Get one with <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.For(System.String)" />.
///
/// Data lives per account and local only, under `user://{platform}/{userId}/mod_data/` next to the other account
/// data, outside `modded/` and outside Steam Cloud. The data calls (<see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.WriteText(System.String,System.String)" />, <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadText(System.String)" />,
/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.List" /> and the rest) take a name relative to the data folder with `/` between subfolders, such as
/// `settings.json` or `portraits/ironclad.png`, and the folder calls (<see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.CreateFolder(System.String)" />,
/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.DeleteFolder(System.String)" />, <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Move(System.String,System.String)" />) take subfolder names under the same rules. Any file name and
/// extension is allowed. A name is at most 72 characters, `/` included, and no segment may be empty, `.` or `..`,
/// start with a dot (those are kept for the game's temp files), end with a dot or a space, contain a control character
/// or one of &lt; &gt; : " \ | ? *, or be a Windows device name such as `CON` or `com1.txt`. A name that resolves
/// outside the data folder, through a link at any level, is refused. Reads and writes follow a link that stays inside;
/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Delete(System.String)" /> and <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.DeleteFolder(System.String)" /> remove the link itself, and <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Move(System.String,System.String)" /> refuses to move
/// a link. Mods can't make links through this API, so any link here is one the player made. A refused call returns
/// false (or null, or an empty list) and logs why, to the game log and to the mod's own log.
///
/// Tying the object to a mod stops accidents, not a hostile mod: mods run with full trust.
/// </summary>
public sealed class ModStorage
{
	/// <summary>
	/// What the root object and its <see cref="P:MegaCrit.Sts2.Core.Modding.ModStorage.Scratch" /> share: everything except which folder the data calls use.
	/// </summary>
	private sealed class ModRoot
	{
		public required string modId;

		public required string modFolder;

		public required string rootDir;

		public readonly Lock writeLock = new Lock();

		public readonly Lock logLock = new Lock();

		public bool logStarted;

		public required (string Path, string Label)[] pathsToHide;

		/// <summary>
		/// Replaces the folders in an exception message with labels. Messages from .NET and Godot carry full paths,
		/// which hold the player's OS user name and platform account id, and the mod's log is a file players post.
		/// </summary>
		public string HidePaths(string text)
		{
			(string, string)[] array = pathsToHide;
			for (int i = 0; i < array.Length; i++)
			{
				(string, string) tuple = array[i];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				text = text.Replace(item, item2);
			}
			return text;
		}
	}

	private static readonly ConditionalWeakTable<Mod, ModStorage> _byMod = new ConditionalWeakTable<Mod, ModStorage>();

	private static readonly Lock _byModLock = new Lock();

	private readonly ModRoot _root;

	private readonly string _dataDir;

	private readonly ModStorage _scratch;

	private const int _maxPackListDepth = 32;

	/// <summary>
	/// The folder under the account folder that holds every mod's own folder.
	/// </summary>
	internal static string AccountFolderName => "mod_data";

	/// <summary>
	/// The id of the mod this object belongs to.
	/// </summary>
	public string ModId => _root.modId;

	/// <summary>
	/// Storage for temporary data. This is the same as the mod's normal storage, except that the data calls (e.g.
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.WriteText(System.String,System.String)" />) use a scratch folder which is cleared every time the game starts.
	/// </summary>
	public ModStorage Scratch => _scratch;

	/// <summary>
	/// Whether a loaded pck has a res:// path. Tests replace it, since loading a real pck switches res:// folder
	/// access to the packs for the rest of the test run.
	/// </summary>
	internal static Func<string, bool> PackHasFile { get; set; } = IsInLoadedPacks;

	/// <param name="modId">The mod's manifest id.</param>
	/// <param name="modFolder">The folder holding the mod's manifest, as an OS path.</param>
	/// <param name="rootDir">The mod's own folder under `mod_data`, as an OS path.</param>
	internal ModStorage(string modId, string modFolder, string rootDir)
	{
		_root = new ModRoot
		{
			modId = modId,
			modFolder = modFolder,
			rootDir = rootDir,
			pathsToHide = PathsToHide(rootDir, modFolder)
		};
		_dataDir = Path.Join(rootDir, "data");
		_scratch = new ModStorage(_root, Path.Join(rootDir, "scratch"));
		_scratch.ClearFolder();
		RemoveTempFiles();
	}

	private ModStorage(ModRoot root, string scratchDir)
	{
		_root = root;
		_dataDir = scratchDir;
		_scratch = this;
	}

	private static (string Path, string Label)[] PathsToHide(string rootDir, string modFolder)
	{
		int num = 2;
		List<(string, string)> list = new List<(string, string)>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<(string, string)> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = (rootDir, "<mod storage>");
		num2++;
		span[num2] = (modFolder, "<mod folder>");
		List<(string, string)> list2 = list;
		foreach (var (path, item) in list2.ToList())
		{
			try
			{
				list2.Add((ModStorageRules.ResolveLinks(path), item));
			}
			catch (IOException)
			{
			}
		}
		list2.Add((ProjectSettings.GlobalizePath("user://"), "user://"));
		foreach (var (text, item2) in list2.ToList())
		{
			if (text.Length > 0)
			{
				list2.Add((Path.GetFullPath(text), item2));
			}
		}
		return (from p in list2.Where<(string, string)>(((string Path, string Label) p) => p.Path.Length > 1).DistinctBy<(string, string), string>(((string Path, string Label) p) => p.Path)
			orderby p.Path.Length descending
			select p).ToArray();
	}

	private static Mod? FindMod(string modId)
	{
		int num = 1;
		while (true)
		{
			try
			{
				Mod mod = null;
				IReadOnlyList<Mod> mods = ModManager.Mods;
				for (int i = 0; i < mods.Count; i++)
				{
					Mod mod2 = mods[i];
					if (!(mod2?.manifest?.id != modId) && (mod == null || LoadPreference(mod2) < LoadPreference(mod)))
					{
						mod = mod2;
					}
				}
				return mod;
			}
			catch (Exception ex) when (((ex is IndexOutOfRangeException || ex is ArgumentOutOfRangeException) ? true : false) && num < 3)
			{
			}
			num++;
		}
	}

	private static int LoadPreference(Mod mod)
	{
		return mod.state switch
		{
			ModLoadState.Loaded => 0, 
			ModLoadState.None => 1, 
			_ => 2, 
		};
	}

	/// <summary>
	/// Returns the storage object for the mod with this manifest id, the same object on every call. Works while the
	/// mod's initializer is running. Throws <see cref="T:System.ArgumentException" /> when no mod in the mod list has this id.
	/// </summary>
	public static ModStorage For(string modId)
	{
		if (!ModIdValidator.IsValid(modId))
		{
			throw new ArgumentException("'" + modId + "' is not a valid mod id", "modId");
		}
		Mod mod = FindMod(modId);
		if (mod == null || mod.DiscoveredPath == null)
		{
			throw new ArgumentException("No mod with id '" + modId + "' is in the mod list", "modId");
		}
		using (_byModLock.EnterScope())
		{
			if (!_byMod.TryGetValue(mod, out ModStorage value))
			{
				string accountScopedBasePath = UserDataPathProvider.GetAccountScopedBasePath(AccountFolderName);
				string rootDir = ProjectSettings.GlobalizePath(accountScopedBasePath.PathJoin(ModStorageRules.FolderNameFor(modId)));
				value = new ModStorage(modId, mod.DiscoveredPath, rootDir);
				_byMod.Add(mod, value);
			}
			return value;
		}
	}

	/// <summary>
	/// Writes <paramref name="text" /> as UTF-8, replacing the file. Returns false, and logs why, if the write is
	/// refused or fails.
	/// </summary>
	public bool WriteText(string name, string text)
	{
		return WriteBytes(name, Encoding.UTF8.GetBytes(text ?? ""));
	}

	/// <summary>
	/// Writes <paramref name="data" />, replacing the file in one step, and creates any missing subfolders. Returns
	/// false, and logs why, if the write is refused (a bad name, null data, a path that resolves outside the folder, a
	/// file where a subfolder should be) or fails.
	/// </summary>
	public bool WriteBytes(string name, byte[] data)
	{
		if (data == null)
		{
			return Refuse("write", name, "the data is null");
		}
		string text = DataPath(name, "write");
		if (text != null)
		{
			return ReplaceFile("write", name, text, data);
		}
		return false;
	}

	/// <summary>
	/// Writes <paramref name="data" /> to the resolved <paramref name="path" /> through a temp file and replaces the file
	/// in one step, creating missing subfolders.
	/// </summary>
	private bool ReplaceFile(string action, string name, string path, byte[] data)
	{
		using (_root.writeLock.EnterScope())
		{
			string tempPath = TempPathFor(path);
			bool flag = false;
			try
			{
				if (Directory.Exists(path))
				{
					return Refuse(action, name, "a folder has that name");
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				flag = true;
				RetryWrite(name, delegate
				{
					File.Delete(tempPath);
					using FileStream fileStream = new FileStream(tempPath, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None);
					fileStream.Write(data);
					fileStream.Flush(flushToDisk: true);
				});
				RetryWrite(name, delegate
				{
					File.Move(tempPath, path, overwrite: true);
				});
				return true;
			}
			catch (Exception e)
			{
				if (flag)
				{
					TryDelete(tempPath);
				}
				return Refuse(action, name, Describe(e));
			}
		}
	}

	/// <summary>
	/// Appends <paramref name="text" /> as UTF-8 to the end of the file, creating the file and any missing subfolders.
	/// See <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.AppendBytes(System.String,System.Byte[])" />.
	/// </summary>
	public bool AppendText(string name, string text)
	{
		return AppendBytes(name, Encoding.UTF8.GetBytes(text ?? ""));
	}

	/// <summary>
	/// Appends <paramref name="data" /> to the end of the file, creating the file and any missing subfolders. Unlike
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.WriteBytes(System.String,System.Byte[])" /> this writes into the file in place, so it is not all or nothing: a crash or a full disk
	/// partway through can leave part of <paramref name="data" /> at the end. Returns false, and logs why, if the append
	/// is refused or fails.
	/// </summary>
	public bool AppendBytes(string name, byte[] data)
	{
		if (data == null)
		{
			return Refuse("append", name, "the data is null");
		}
		string path = DataPath(name, "append");
		if (path == null)
		{
			return false;
		}
		using (_root.writeLock.EnterScope())
		{
			try
			{
				if (Directory.Exists(path))
				{
					return Refuse("append", name, "a folder has that name");
				}
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				FileStream opened = null;
				RetryWrite(name, delegate
				{
					opened = new FileStream(path, FileMode.Append, System.IO.FileAccess.Write, FileShare.Read);
				});
				using FileStream fileStream = opened;
				fileStream.Write(data);
				fileStream.Flush(flushToDisk: true);
				return true;
			}
			catch (Exception e)
			{
				return Refuse("append", name, Describe(e));
			}
		}
	}

	/// <summary>
	/// Reads the file as UTF-8 text. Returns null if the name is refused or there is no such file.
	/// </summary>
	public string? ReadText(string name)
	{
		byte[] array = ReadBytes(name);
		if (array != null)
		{
			return DecodeText(array);
		}
		return null;
	}

	/// <summary>
	/// Reads the file. Returns null if the name is refused or there is no such file.
	/// </summary>
	public byte[]? ReadBytes(string name)
	{
		string text = DataPath(name, "read");
		if (text == null || !File.Exists(text))
		{
			return null;
		}
		try
		{
			return ReadShared(text);
		}
		catch (Exception e)
		{
			Refuse("read", name, Describe(e));
			return null;
		}
	}

	/// <summary>
	/// Whether the file exists. False if the name is refused or names a folder.
	/// </summary>
	public bool Exists(string name)
	{
		string text = DataPath(name, "check");
		if (text != null)
		{
			return File.Exists(text);
		}
		return false;
	}

	/// <summary>
	/// Every file in the folder and its subfolders, as names relative to it with `/` between segments, sorted.
	/// Linked subfolders are not walked, and temp files from interrupted writes are left out.
	/// </summary>
	public IReadOnlyList<string> List()
	{
		return ListFrom(_dataDir, "");
	}

	/// <summary>
	/// Every file in the subfolder <paramref name="folder" /> and its own subfolders, like <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.List" />. The
	/// names are relative to the data folder, as the other calls take them, so they start with
	/// <paramref name="folder" /> and `/`. Empty if the name is refused or there is no such folder.
	/// </summary>
	public IReadOnlyList<string> List(string folder)
	{
		string text = DataPath(folder, "list");
		if (text != null)
		{
			return ListFrom(text, folder + "/");
		}
		return new List<string>();
	}

	private List<string> ListFrom(string dir, string prefix)
	{
		List<string> list = new List<string>();
		using (_root.writeLock.EnterScope())
		{
			try
			{
				foreach (var item2 in EnumerateDataFiles(dir, prefix))
				{
					string item = item2.Name;
					if (DataPath(item, null) != null)
					{
						list.Add(item);
					}
				}
			}
			catch (Exception e)
			{
				Log.Warn("ModStorage(" + _root.modId + "): couldn't list the data folder: " + Describe(e));
			}
		}
		list.Sort(StringComparer.Ordinal);
		return list;
	}

	/// <summary>
	/// Deletes the file (a link, not what it points to), along with anything an interrupted write left behind.
	/// Subfolders are kept, even when this leaves them empty. Returns true when nothing is left, including when there
	/// was no such file, and false, logging why, if the name is refused or the delete fails.
	/// </summary>
	public bool Delete(string name)
	{
		string text = DataPath(name, "delete", followLastLink: false);
		if (text == null)
		{
			return false;
		}
		using (_root.writeLock.EnterScope())
		{
			try
			{
				if (!Directory.Exists(Path.GetDirectoryName(text)))
				{
					return true;
				}
				File.Delete(text);
				File.Delete(TempPathFor(text));
				return true;
			}
			catch (Exception e)
			{
				return Refuse("delete", name, Describe(e));
			}
		}
	}

	/// <summary>
	/// Moves or renames a file or a subfolder, creating any missing parent folders of <paramref name="to" />. A file
	/// replaces an existing file at <paramref name="to" /> in one step, as a write does. A folder is moved only when
	/// nothing has the name <paramref name="to" /> yet, never into itself, and only when every name inside it stays
	/// within the length limit. A link at <paramref name="from" /> is not moved. Returns false, and logs why, if either
	/// name is refused, <paramref name="from" /> is a link or missing, a name inside would get too long, or the move
	/// fails.
	/// </summary>
	public bool Move(string from, string to)
	{
		string fromPath = DataPath(from, "move", followLastLink: false);
		if (fromPath == null)
		{
			return false;
		}
		string toPath = DataPath(to, "move", followLastLink: false);
		if (toPath == null)
		{
			return false;
		}
		using (_root.writeLock.EnterScope())
		{
			try
			{
				if (new FileInfo(fromPath).LinkTarget != null)
				{
					return Refuse("move", from, "it is a link");
				}
				if (File.Exists(fromPath))
				{
					if (Directory.Exists(toPath))
					{
						return Refuse("move", to, "a folder has that name");
					}
					Directory.CreateDirectory(Path.GetDirectoryName(toPath));
					RetryWrite(to, delegate
					{
						File.Move(fromPath, toPath, overwrite: true);
					});
					return true;
				}
				if (Directory.Exists(fromPath))
				{
					if (ModStorageRules.IsInside(toPath, fromPath))
					{
						return Refuse("move", to, "it is inside the folder being moved");
					}
					if ((!string.Equals(fromPath, toPath, ModStorageRules.PathComparison) || !(Path.GetFileName(fromPath) != Path.GetFileName(toPath)) || !(Path.GetDirectoryName(fromPath) == Path.GetDirectoryName(toPath))) && (File.Exists(toPath) || Directory.Exists(toPath)))
					{
						return Refuse("move", to, "something already has that name");
					}
					string text = FirstNameTooLongAfterMove(fromPath, from, to);
					if (text != null)
					{
						return Refuse("move", to, $"'{from}/{text}' would be longer than {72} characters");
					}
					Directory.CreateDirectory(Path.GetDirectoryName(toPath));
					RetryWrite(to, delegate
					{
						Directory.Move(fromPath, toPath);
					});
					return true;
				}
				return Refuse("move", from, "there is no such file or folder");
			}
			catch (Exception e)
			{
				return Refuse("move", from, Describe(e));
			}
		}
	}

	/// <summary>
	/// Copies a file, replacing an existing file at <paramref name="to" /> in one step, as a write does, and creating
	/// missing subfolders. Folders are not copied. Returns false, and logs why, if either name is refused,
	/// <paramref name="from" /> is not a file, or the copy fails.
	/// </summary>
	public bool Copy(string from, string to)
	{
		string text = DataPath(from, "copy");
		if (text == null)
		{
			return false;
		}
		string text2 = DataPath(to, "copy");
		if (text2 == null)
		{
			return false;
		}
		if (!File.Exists(text))
		{
			return Refuse("copy", from, "there is no such file");
		}
		byte[] data;
		try
		{
			data = ReadShared(text);
		}
		catch (Exception e)
		{
			return Refuse("copy", from, Describe(e));
		}
		return ReplaceFile("copy", to, text2, data);
	}

	/// <summary>
	/// Creates the subfolder and any missing parents. Folder names follow the same rules as file names. Returns true
	/// when the folder exists afterwards, and false, logging why, if the name is refused, a file has the name, or the
	/// create fails.
	/// </summary>
	public bool CreateFolder(string name)
	{
		string text = DataPath(name, "create folder");
		if (text == null)
		{
			return false;
		}
		using (_root.writeLock.EnterScope())
		{
			try
			{
				if (File.Exists(text))
				{
					return Refuse("create folder", name, "a file has that name");
				}
				Directory.CreateDirectory(text);
				return true;
			}
			catch (Exception e)
			{
				return Refuse("create folder", name, Describe(e));
			}
		}
	}

	/// <summary>
	/// Deletes the subfolder and everything in it. A link inside it is removed, not followed, and so is the subfolder
	/// itself when it is a link to a folder inside the data folder; a link pointing outside is refused, like any name
	/// that resolves outside. The data folder itself can't be deleted, since a name can't be empty. Returns true when
	/// nothing is left, including when there was no such folder, and false, logging why, if the name is refused, names
	/// a file, or the delete fails.
	/// </summary>
	public bool DeleteFolder(string name)
	{
		string text = DataPath(name, "delete folder", followLastLink: false);
		if (text == null)
		{
			return false;
		}
		using (_root.writeLock.EnterScope())
		{
			try
			{
				if (File.Exists(text))
				{
					return Refuse("delete folder", name, "it is a file");
				}
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
				return true;
			}
			catch (Exception e)
			{
				return Refuse("delete folder", name, Describe(e));
			}
		}
	}

	/// <summary>
	/// Whether the subfolder exists. False if the name is refused or names a file.
	/// </summary>
	public bool FolderExists(string name)
	{
		string text = DataPath(name, "check");
		if (text != null)
		{
			return Directory.Exists(text);
		}
		return false;
	}

	/// <summary>
	/// Appends a line to the mod's own log file, which starts empty on the first line of each launch.
	/// </summary>
	public void WriteLog(string message)
	{
		string text = Path.Join(_root.rootDir, "log.txt");
		using (_root.logLock.EnterScope())
		{
			string contents = $"[{Log.Timestamp}] {message}\n";
			try
			{
				Directory.CreateDirectory(_root.rootDir);
				if (_root.logStarted)
				{
					File.AppendAllText(text, contents);
					return;
				}
				try
				{
					File.Delete(text);
				}
				catch (IOException) when (new FileInfo(text).LinkTarget == null)
				{
				}
				File.WriteAllText(text, contents);
				_root.logStarted = true;
			}
			catch (Exception e)
			{
				Log.Warn("ModStorage(" + _root.modId + "): couldn't write to the mod log: " + Describe(e));
			}
		}
	}

	/// <summary>
	/// Opens the mod's folder (data, scratch and log) in the system file manager.
	/// </summary>
	public void ShowFolder()
	{
		try
		{
			Directory.CreateDirectory(_root.rootDir);
		}
		catch (Exception e)
		{
			Log.Warn("ModStorage(" + _root.modId + "): couldn't create the mod folder: " + Describe(e));
			return;
		}
		Error error = OS.ShellShowInFileManager(_root.rootDir);
		if (error != Error.Ok)
		{
			Log.Warn($"ModStorage({_root.modId}): couldn't open the mod folder: {error}");
		}
	}

	/// <summary>
	/// Reads a file from the mod's own folder, the one holding its manifest. `/` separates subfolders. Returns null if
	/// the name is refused, the file resolves outside the folder (links included), or there is no such file.
	/// </summary>
	public byte[]? ReadModFolderBytes(string name)
	{
		string text = ModFolderPath(name, "read");
		if (text == null || !File.Exists(text))
		{
			return null;
		}
		try
		{
			return ReadShared(text);
		}
		catch (Exception e)
		{
			Refuse("read", name, Describe(e));
			return null;
		}
	}

	/// <summary>
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadModFolderBytes(System.String)" /> as UTF-8 text.
	/// </summary>
	public string? ReadModFolderText(string name)
	{
		byte[] array = ReadModFolderBytes(name);
		if (array != null)
		{
			return DecodeText(array);
		}
		return null;
	}

	/// <summary>
	/// Whether <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadModFolderBytes(System.String)" /> would find the file.
	/// </summary>
	public bool ModFolderFileExists(string name)
	{
		string text = ModFolderPath(name, "check");
		if (text != null)
		{
			return File.Exists(text);
		}
		return false;
	}

	/// <summary>
	/// Every file in the mod's own folder and its subfolders that <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadModFolderBytes(System.String)" /> can read, as names
	/// relative to the folder with `/` between segments, sorted. Linked subfolders are not walked.
	/// </summary>
	public IReadOnlyList<string> ListModFolder()
	{
		List<string> list = new List<string>();
		try
		{
			string text = ModStorageRules.ResolveLinks(_root.modFolder);
			if (Directory.Exists(text))
			{
				ListModFolderRecursive(text, "", list);
			}
		}
		catch (Exception e)
		{
			Log.Warn("ModStorage(" + _root.modId + "): couldn't list the mod folder: " + Describe(e));
		}
		list.Sort(StringComparer.Ordinal);
		return list;
	}

	private void ListModFolderRecursive(string dir, string prefix, List<string> names)
	{
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			AttributesToSkip = FileAttributes.None
		};
		foreach (string item in Directory.EnumerateFiles(dir, "*", enumerationOptions))
		{
			string text = prefix + Path.GetFileName(item);
			if (ModFolderPath(text, null) != null)
			{
				names.Add(text);
			}
		}
		foreach (string item2 in Directory.EnumerateDirectories(dir, "*", enumerationOptions))
		{
			if (new DirectoryInfo(item2).LinkTarget == null)
			{
				ListModFolderRecursive(item2, prefix + Path.GetFileName(item2) + "/", names);
			}
		}
	}

	/// <summary>
	/// Reads a file under `res://&lt;id&gt;/`, where the mod's pck puts its files. `/` separates subfolders. Returns
	/// null if the name is refused or no loaded pck has the file; a loose file on disk is not read. An imported
	/// resource (a texture, a scene) is stored converted, so load those with <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Load``1(System.String)" />.
	/// </summary>
	public byte[]? ReadPackBytes(string name)
	{
		string text = PackPath(name, "read");
		if (text == null || !PackHasFile(text))
		{
			return null;
		}
		byte[] fileAsBytes = Godot.FileAccess.GetFileAsBytes(text);
		Error openError = Godot.FileAccess.GetOpenError();
		if (openError == Error.Ok)
		{
			return fileAsBytes;
		}
		Refuse("read", name, openError.ToString());
		return null;
	}

	/// <summary>
	/// <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadPackBytes(System.String)" /> as UTF-8 text.
	/// </summary>
	public string? ReadPackText(string name)
	{
		byte[] array = ReadPackBytes(name);
		if (array != null)
		{
			return DecodeText(array);
		}
		return null;
	}

	/// <summary>
	/// Whether <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.ReadPackBytes(System.String)" /> would find the file.
	/// </summary>
	public bool PackFileExists(string name)
	{
		string text = PackPath(name, "check");
		if (text != null)
		{
			return PackHasFile(text);
		}
		return false;
	}

	/// <summary>
	/// Every file under `res://&lt;id&gt;/` and its subfolders, as names relative to it with `/` between segments,
	/// sorted. In an exported pck this lists the stored files, so `.import` and `.remap` entries show up instead of
	/// the resources they stand for.
	/// </summary>
	public IReadOnlyList<string> ListPack()
	{
		List<string> list = new List<string>();
		string text = ModStorageRules.CheckPackId(_root.modId);
		if (text != null)
		{
			Refuse("list", "", text);
			return list;
		}
		ListPackRecursive("res://" + _root.modId, "", 0, list);
		list.Sort(StringComparer.Ordinal);
		return list;
	}

	private void ListPackRecursive(string dir, string prefix, int depth, List<string> names)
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
			string text2 = prefix + text;
			if (ModStorageRules.CheckShippedName(text2) == null)
			{
				names.Add(text2);
			}
		}
		string[] directories = dirAccess.GetDirectories();
		foreach (string text3 in directories)
		{
			if (ModStorageRules.CheckShippedName(prefix + text3) == null)
			{
				ListPackRecursive(dir + "/" + text3, prefix + text3 + "/", depth + 1, names);
			}
		}
	}

	/// <summary>
	/// Loads the Godot resource `res://&lt;id&gt;/&lt;name&gt;` through <see cref="T:Godot.ResourceLoader" />. Returns null if
	/// the name is refused, no loaded pck has the resource (or the `.import` or `.remap` entry an export stores in its
	/// place), or it isn't a <typeparamref name="T" />.
	/// </summary>
	public T? Load<T>(string name) where T : Resource
	{
		string text = PackPath(name, "load");
		if (text == null || !PackHasResource(text) || !ResourceLoader.Exists(text))
		{
			return null;
		}
		return ResourceLoader.Load(text, "", ResourceLoader.CacheMode.Reuse) as T;
	}

	/// <summary>
	/// Whether <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Load``1(System.String)" /> would find a resource at `res://&lt;id&gt;/&lt;name&gt;`.
	/// </summary>
	public bool ResourceExists(string name)
	{
		string text = PackPath(name, "check");
		if (text != null && PackHasResource(text))
		{
			return ResourceLoader.Exists(text);
		}
		return false;
	}

	internal static void ResetPackHasFileForTests()
	{
		PackHasFile = IsInLoadedPacks;
	}

	private static bool IsInLoadedPacks(string path)
	{
		using DirAccess dirAccess = DirAccess.Open("res://");
		return dirAccess?.FileExists(path) ?? false;
	}

	private static bool PackHasResource(string path)
	{
		if (!PackHasFile(path) && !PackHasFile(path + ".import"))
		{
			return PackHasFile(path + ".remap");
		}
		return true;
	}

	/// <summary>
	/// The OS path for a data name, or null (logged when <paramref name="action" /> is set) if the name is refused or
	/// resolves outside the folder.
	/// </summary>
	private string? DataPath(string name, string? action, bool followLastLink = true)
	{
		string text = ModStorageRules.CheckDataName(name);
		if (text != null)
		{
			if (action != null)
			{
				Refuse(action, name, text);
			}
			return null;
		}
		return ContainedPath(_dataDir, name, action, followLastLink);
	}

	private string? ModFolderPath(string name, string? action)
	{
		string text = ModStorageRules.CheckShippedName(name);
		if (text != null)
		{
			if (action != null)
			{
				Refuse(action, name, text);
			}
			return null;
		}
		return ContainedPath(_root.modFolder, name, action);
	}

	private string? PackPath(string name, string action)
	{
		string text = ModStorageRules.CheckPackId(_root.modId) ?? ModStorageRules.CheckShippedName(name);
		if (text == null)
		{
			return "res://" + _root.modId + "/" + name;
		}
		Refuse(action, name, text);
		return null;
	}

	/// <summary>
	/// The resolved OS path for <paramref name="relativePath" /> (checked, `/` between segments) under
	/// <paramref name="folder" />, or null if any level of it resolves outside the folder.
	/// </summary>
	private string? ContainedPath(string folder, string relativePath, string? action, bool followLastLink = true)
	{
		try
		{
			string text = ModStorageRules.ResolveInside(folder, relativePath, followLastLink);
			if (text != null)
			{
				return text;
			}
			if (action != null)
			{
				Refuse(action, relativePath, "it resolves outside the mod's folder");
			}
			return null;
		}
		catch (Exception e)
		{
			if (action != null)
			{
				Refuse(action, relativePath, Describe(e));
			}
			return null;
		}
	}

	private void ClearFolder()
	{
		try
		{
			if (Directory.Exists(_dataDir))
			{
				Directory.Delete(_dataDir, recursive: true);
			}
		}
		catch (Exception e)
		{
			Log.Warn("ModStorage(" + _root.modId + "): couldn't clear the scratch folder: " + Describe(e));
		}
	}

	private void RemoveTempFiles()
	{
		try
		{
			foreach (var item2 in EnumerateDataFiles(_dataDir, ""))
			{
				string item = item2.Path;
				if (ModStorageRules.IsTempName(Path.GetFileName(item)))
				{
					File.Delete(item);
				}
			}
		}
		catch (Exception e)
		{
			Log.Warn("ModStorage(" + _root.modId + "): couldn't remove leftover temp files: " + Describe(e));
		}
	}

	/// <summary>
	/// Every file under <paramref name="dir" /> as (OS path, data name), the name being <paramref name="prefix" /> plus
	/// the path below the folder with `/`. Linked subfolders are not walked, nor subfolders whose names would already be
	/// over the length limit, which no data call can reach.
	/// </summary>
	private static IEnumerable<(string Path, string Name)> EnumerateDataFiles(string dir, string prefix)
	{
		if (!Directory.Exists(dir))
		{
			yield break;
		}
		EnumerationOptions options = new EnumerationOptions
		{
			AttributesToSkip = FileAttributes.None
		};
		Stack<(string Dir, string Prefix)> pending = new Stack<(string, string)>(new global::_003C_003Ez__ReadOnlySingleElementList<(string, string)>((dir, prefix)));
		(string Dir, string Prefix) next;
		while (pending.TryPop(out next))
		{
			foreach (string item in Directory.EnumerateFiles(next.Dir, "*", options))
			{
				yield return (Path: item, Name: next.Prefix + Path.GetFileName(item));
			}
			foreach (string item2 in Directory.EnumerateDirectories(next.Dir, "*", options))
			{
				string text = next.Prefix + Path.GetFileName(item2) + "/";
				if (text.Length < 72 && new DirectoryInfo(item2).LinkTarget == null)
				{
					pending.Push((item2, text));
				}
			}
		}
	}

	/// <summary>
	/// The first name inside the folder <paramref name="from" />, relative to it, that the data calls can reach now but
	/// not after renaming the folder to <paramref name="to" />, because the full name would pass the length limit. Null
	/// when there is none. Linked subfolders are not walked, as in <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.EnumerateDataFiles(System.String,System.String)" />.
	/// </summary>
	private static string? FirstNameTooLongAfterMove(string fromPath, string from, string to)
	{
		if (to.Length <= from.Length)
		{
			return null;
		}
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			AttributesToSkip = FileAttributes.None
		};
		Stack<(string, string)> stack = new Stack<(string, string)>(new global::_003C_003Ez__ReadOnlySingleElementList<(string, string)>((fromPath, "")));
		(string, string) result;
		while (stack.TryPop(out result))
		{
			foreach (string item in Directory.EnumerateFileSystemEntries(result.Item1, "*", enumerationOptions))
			{
				string text = result.Item2 + Path.GetFileName(item);
				if (ModStorageRules.CheckDataName(from + "/" + text) == null)
				{
					if (to.Length + 1 + text.Length > 72)
					{
						return text;
					}
					if (Directory.Exists(item) && new DirectoryInfo(item).LinkTarget == null)
					{
						stack.Push((item, text + "/"));
					}
				}
			}
		}
		return null;
	}

	private static string TempPathFor(string path)
	{
		return Path.Join(Path.GetDirectoryName(path), ModStorageRules.TempNameFor(Path.GetFileName(path)));
	}

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch
		{
		}
	}

	private static string DecodeText(byte[] bytes)
	{
		ReadOnlySpan<byte> readOnlySpan = bytes;
		if (readOnlySpan.StartsWith(Encoding.UTF8.Preamble))
		{
			int length = Encoding.UTF8.Preamble.Length;
			readOnlySpan = readOnlySpan.Slice(length, readOnlySpan.Length - length);
		}
		return Encoding.UTF8.GetString(readOnlySpan);
	}

	/// <summary>
	/// Retries a write that antivirus, cloud sync or an indexer briefly blocks, like <see cref="T:MegaCrit.Sts2.Core.Saves.FileWriteRetry" />,
	/// but logs through <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorage.Describe(System.Exception)" /> so no full path reaches the log. Unlike there, access denied is retried
	/// too: on Windows, MoveFileEx reports a target that is open elsewhere as access denied.
	/// </summary>
	private void RetryWrite(string name, Action attempt)
	{
		int num = 1;
		while (true)
		{
			try
			{
				attempt();
				break;
			}
			catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? true : false) && num < 4)
			{
				Log.Warn($"ModStorage({_root.modId}): writing '{name}' failed (attempt {num}/{4}), retrying: {Describe(ex)}");
				Thread.Sleep(50);
			}
			num++;
		}
	}

	/// <summary>
	/// Reads a whole file with delete sharing, so a read on one thread blocks a write or delete on another as little as
	/// the OS allows. The write retries cover the rest.
	/// </summary>
	private static byte[] ReadShared(string path)
	{
		using FileStream fileStream = new FileStream(path, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		byte[] array = new byte[fileStream.Length];
		fileStream.ReadExactly(array);
		return array;
	}

	private string Describe(Exception e)
	{
		return e.GetType().Name + ": " + _root.HidePaths(e.Message);
	}

	/// <summary>
	/// Logs a refusal to the game log and the mod's log. Only the mod-relative name is logged: the full path holds the
	/// player's platform account id.
	/// </summary>
	private bool Refuse(string action, string? name, string reason)
	{
		string text = $"ModStorage({_root.modId}): refused to {action} '{name}': {reason}";
		Log.Warn(text);
		WriteLog(text);
		return false;
	}
}
