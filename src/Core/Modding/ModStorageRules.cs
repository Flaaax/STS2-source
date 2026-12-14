using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MegaCrit.Sts2.Core.Modding;

/// <summary>
/// The name, folder and containment rules behind <see cref="T:MegaCrit.Sts2.Core.Modding.ModStorage" />.
/// </summary>
internal static class ModStorageRules
{
	/// <summary>
	/// The longest data name, `/` separators included.
	/// </summary>
	public const int maxDataNameLength = 72;

	private const int _maxLinkDepth = 32;

	private const string _tempPrefix = ".";

	private const string _tempSuffix = ".tmp";

	private static readonly char[] _invalidNameChars = new char[9] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

	private static readonly string[] _reservedDeviceNames = new string[32]
	{
		"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM0", "COM1", "COM2", "COM3",
		"COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³", "LPT0",
		"LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹",
		"LPT²", "LPT³"
	};

	/// <summary>
	/// Compares paths the way the file system does closely enough for containment: case-sensitive on
	/// Linux, case-insensitive on Windows and on macOS's default volumes.
	/// </summary>
	public static StringComparison PathComparison
	{
		get
		{
			if (!OperatingSystem.IsLinux())
			{
				return StringComparison.OrdinalIgnoreCase;
			}
			return StringComparison.Ordinal;
		}
	}

	/// <summary>
	/// Checks a name in the mod's data or scratch folder. Returns null when the name is allowed, otherwise why not.
	/// `/` separates subfolders, at most <see cref="F:MegaCrit.Sts2.Core.Modding.ModStorageRules.maxDataNameLength" /> characters in all. Any file name or extension
	/// is allowed, but each segment must not be empty, `.` or `..`, start with a dot (those names are kept for the
	/// game's temp files), end with a dot or a space, contain a control character or one of &lt; &gt; : " \ | ? *
	/// (on Windows `a.dll:b.json` writes an NTFS stream on `a.dll`), or be a Windows device name such as `CON` or
	/// `com1.txt`.
	/// </summary>
	public static string? CheckDataName(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "the name is empty";
		}
		if (name.Length > 72)
		{
			return $"the name is longer than {72} characters";
		}
		string[] array = name.Split('/');
		foreach (string text in array)
		{
			string text2 = CheckSegment(text);
			if (text2 != null)
			{
				return text2;
			}
			if (text.StartsWith('.'))
			{
				return "a name or folder starts with a dot";
			}
		}
		return null;
	}

	/// <summary>
	/// The file an interrupted write leaves next to <paramref name="fileName" />, one segment. No data name can be a
	/// temp name, because <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorageRules.CheckDataName(System.String)" /> refuses a leading dot.
	/// </summary>
	public static string TempNameFor(string fileName)
	{
		return "." + fileName + ".tmp";
	}

	/// <summary>
	/// Whether a file name, one segment, matches the `.&lt;name&gt;.tmp` form <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorageRules.TempNameFor(System.String)" /> returns.
	/// </summary>
	public static bool IsTempName(string fileName)
	{
		if (fileName.Length > ".".Length + ".tmp".Length && fileName.StartsWith(".", StringComparison.Ordinal))
		{
			return fileName.EndsWith(".tmp", StringComparison.Ordinal);
		}
		return false;
	}

	/// <summary>
	/// Checks a name for the mod's shipped files, in its own folder or under `res://&lt;id&gt;/`. Returns null when
	/// the name is allowed, otherwise why not. `/` separates subfolders. Each segment must not be empty, `.` or `..`,
	/// end with a dot or a space, contain a control character or one of &lt; &gt; : " \ | ? *, or be a Windows device
	/// name. Unlike a data name, a segment may start with a dot.
	/// </summary>
	public static string? CheckShippedName(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return "the name is empty";
		}
		if (name.StartsWith('/'))
		{
			return "the name starts with /";
		}
		string[] array = name.Split('/');
		foreach (string segment in array)
		{
			string text = CheckSegment(segment);
			if (text != null)
			{
				return text;
			}
		}
		return null;
	}

	private static string? CheckSegment(string segment)
	{
		if (segment.Length == 0)
		{
			return "the name has an empty folder segment";
		}
		if ((segment == "." || segment == "..") ? true : false)
		{
			return "the name has a . or .. segment";
		}
		if (segment.Any(char.IsControl))
		{
			return "the name has a control character";
		}
		if (segment.IndexOfAny(_invalidNameChars) >= 0)
		{
			return "the name has one of < > : \" / \\ | ? *";
		}
		if (segment.EndsWith('.') || segment.EndsWith(' '))
		{
			return "the name ends with a dot or a space";
		}
		int num = segment.IndexOf('.');
		string stem = ((num < 0) ? segment : segment.Substring(0, num)).TrimEnd(' ');
		if (_reservedDeviceNames.Any((string d) => d.Equals(stem, StringComparison.OrdinalIgnoreCase)))
		{
			return "the name is a reserved device name";
		}
		return null;
	}

	/// <summary>
	/// Checks that `res://&lt;id&gt;/` stays one folder of its own. Returns null when it does, otherwise why not. In the
	/// editor res:// is the project folder on disk. Godot opens local Windows paths with a `\\?\` prefix, which keeps
	/// trailing dots and spaces, but not network-share paths (`fix_path` in MegaDot's
	/// drivers/windows/file_access_windows.cpp), and there Windows trims them from a segment: `res://mymod./x` would
	/// read `mymod/x`, and `res://.../x` the project folder itself. In an exported game ModStorage's read calls read
	/// only files a loaded pck has. Load needs a loaded pck to have the resource or its `.import` or `.remap` entry, but
	/// doesn't check where that entry points.
	/// </summary>
	public static string? CheckPackId(string modId)
	{
		if (!modId.EndsWith('.') && !modId.EndsWith(' '))
		{
			return null;
		}
		return "the mod id ends with a dot or a space, so a res:// read could leave res://<id>/";
	}

	/// <summary>
	/// Maps a mod id to its folder name. The id isn't used raw: on Windows `Foo` and `foo`, or `foo.` and `foo`, are
	/// the same folder. The readable part is lowercased ASCII, and the hash of the exact id keeps different ids apart
	/// on case-insensitive file systems.
	/// </summary>
	public static string FolderNameFor(string modId)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = modId.ToLowerInvariant();
		foreach (char c in text)
		{
			if (stringBuilder.Length == 32)
			{
				break;
			}
			StringBuilder stringBuilder2 = stringBuilder;
			bool flag;
			switch (c)
			{
			case '-':
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
			case '_':
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
			case 'g':
			case 'h':
			case 'i':
			case 'j':
			case 'k':
			case 'l':
			case 'm':
			case 'n':
			case 'o':
			case 'p':
			case 'q':
			case 'r':
			case 's':
			case 't':
			case 'u':
			case 'v':
			case 'w':
			case 'x':
			case 'y':
			case 'z':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			stringBuilder2.Append(flag ? c : '_');
		}
		byte[] inArray = SHA256.HashData(Encoding.UTF8.GetBytes(modId));
		return $"{stringBuilder}-{Convert.ToHexStringLower(inArray, 0, 8)}";
	}

	/// <summary>
	/// Returns the absolute path with every link along it resolved, links in parent folders included. Components
	/// past the first missing one are appended as they are. Throws <see cref="T:System.IO.IOException" /> on a link loop.
	/// </summary>
	public static string ResolveLinks(string path)
	{
		return ResolveLinks(path, 0);
	}

	private static string ResolveLinks(string path, int depth)
	{
		if (depth > 32)
		{
			throw new IOException("Too many levels of links");
		}
		string fullPath = Path.GetFullPath(path);
		string pathRoot = Path.GetPathRoot(fullPath);
		string text = fullPath;
		int length = pathRoot.Length;
		string[] array = text.Substring(length, text.Length - length).Split(new char[2]
		{
			Path.DirectorySeparatorChar,
			Path.AltDirectorySeparatorChar
		}, StringSplitOptions.RemoveEmptyEntries);
		string text2 = pathRoot;
		for (int i = 0; i < array.Length; i++)
		{
			string text3 = Path.Combine(text2, array[i]);
			FileInfo fileInfo = new FileInfo(text3);
			string linkTarget = fileInfo.LinkTarget;
			if (linkTarget != null)
			{
				text3 = ResolveLinks(Path.IsPathRooted(linkTarget) ? linkTarget : Path.Combine(text2, linkTarget), depth + 1);
			}
			else if (!fileInfo.Exists && !Directory.Exists(text3))
			{
				return Path.Join(text3, string.Join(Path.DirectorySeparatorChar, array[(i + 1)..]));
			}
			text2 = text3;
		}
		return text2;
	}

	/// <summary>
	/// Resolves <paramref name="relativePath" />, `/` between segments, under <paramref name="folder" /> one level at a
	/// time, links included, and returns the resolved path. Returns null if any level resolves outside the folder, so
	/// a subfolder that is a link to somewhere else is refused even when a link further down points back inside.
	/// With <paramref name="followLastLink" /> false, every level is still checked, but the path returned names the
	/// last segment itself, so a link there is removed or replaced rather than what it points to.
	/// Throws <see cref="T:System.IO.IOException" /> on a link loop.
	/// </summary>
	public static string? ResolveInside(string folder, string relativePath, bool followLastLink = true)
	{
		string text = ResolveLinks(folder);
		string path = text;
		string text2 = text;
		string[] array = relativePath.Split('/');
		string[] array2 = array;
		foreach (string path2 in array2)
		{
			path = text2;
			text2 = ResolveLinks(Path.Join(text2, path2));
			if (!IsInside(text2, text))
			{
				return null;
			}
		}
		if (!followLastLink)
		{
			return Path.Join(path, array[^1]);
		}
		return text2;
	}

	/// <summary>
	/// Whether <paramref name="resolvedPath" /> is strictly inside <paramref name="resolvedRoot" />. Both have to come
	/// from <see cref="M:MegaCrit.Sts2.Core.Modding.ModStorageRules.ResolveLinks(System.String)" />.
	/// </summary>
	public static bool IsInside(string resolvedPath, string resolvedRoot)
	{
		string text = Path.TrimEndingDirectorySeparator(resolvedRoot) + Path.DirectorySeparatorChar;
		if (resolvedPath.Length > text.Length)
		{
			return resolvedPath.StartsWith(text, PathComparison);
		}
		return false;
	}
}
