using System;
using System.Collections.Generic;
using System.IO;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// How the processes of a multiplayer scenario tell each other where they are: each appends entries to its own
/// file in a shared directory and reads the others'. Kept off the game's connection on purpose, because a script
/// that drops a peer or reloads the run has to keep going after that connection is gone.
/// </summary>
/// <remarks>
/// Written with System.IO, not Godot.FileAccess, which reports a failed write as success. An entry another process
/// never sees would stall the whole script with nothing to say why.
/// </remarks>
internal sealed class PeerSync
{
	private sealed record CachedFile(long Length, IReadOnlyDictionary<string, string> Entries);

	private const string _extension = ".steps";

	private const char _separator = '\t';

	private readonly string _directory;

	private readonly string _selfName;

	private readonly Dictionary<string, CachedFile> _cache = new Dictionary<string, CachedFile>();

	public PeerSync(string directory, string selfName)
	{
		_directory = directory;
		_selfName = selfName;
		Directory.CreateDirectory(directory);
	}

	/// <summary>Records that this peer reached <paramref name="key" />, with an optional value for the others to read.</summary>
	public void Publish(string key, string detail = "")
	{
		if (key.Contains('\t') || key.Contains('\n'))
		{
			throw new ArgumentException("A sync key cannot contain a tab or a newline: '" + key + "'", "key");
		}
		string value = $"{key}{9}{detail.Replace('\n', ' ').Replace('\r', ' ')}\n";
		using FileStream stream = new FileStream(PathFor(_selfName), FileMode.Append, FileAccess.Write, FileShare.Read);
		using StreamWriter streamWriter = new StreamWriter(stream);
		streamWriter.Write(value);
	}

	/// <summary>The value <paramref name="peerName" /> published under <paramref name="key" />, or null if it has not.</summary>
	public string? Read(string peerName, string key)
	{
		if (!Load(peerName).TryGetValue(key, out string value))
		{
			return null;
		}
		return value;
	}

	/// <summary>The peers among <paramref name="peerNames" /> that have not published <paramref name="key" />.</summary>
	public List<string> Missing(IEnumerable<string> peerNames, string key)
	{
		List<string> list = new List<string>();
		foreach (string peerName in peerNames)
		{
			if (Read(peerName, key) == null)
			{
				list.Add(peerName);
			}
		}
		return list;
	}

	/// <summary>
	/// Parses the text of a sync file. Only lines that end in a newline count: the last one may still be mid-write.
	/// </summary>
	public static IReadOnlyDictionary<string, string> ParseEntries(string text)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		int num = 0;
		while (true)
		{
			int num2 = text.IndexOf('\n', num);
			if (num2 < 0)
			{
				break;
			}
			int num3 = num;
			string text2 = text.Substring(num3, num2 - num3);
			num = num2 + 1;
			int num4 = text2.IndexOf('\t');
			if (num4 > 0)
			{
				string key = text2.Substring(0, num4);
				string text3 = text2;
				num3 = num4 + 1;
				dictionary[key] = text3.Substring(num3, text3.Length - num3);
			}
		}
		return dictionary;
	}

	private string PathFor(string peerName)
	{
		return Path.Combine(_directory, peerName + ".steps");
	}

	private IReadOnlyDictionary<string, string> Load(string peerName)
	{
		string text = PathFor(peerName);
		FileInfo fileInfo = new FileInfo(text);
		if (!fileInfo.Exists)
		{
			return new Dictionary<string, string>();
		}
		if (_cache.TryGetValue(peerName, out CachedFile value) && value.Length == fileInfo.Length)
		{
			return value.Entries;
		}
		string text2;
		using (FileStream stream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			using StreamReader streamReader = new StreamReader(stream);
			text2 = streamReader.ReadToEnd();
		}
		IReadOnlyDictionary<string, string> readOnlyDictionary = ParseEntries(text2);
		_cache[peerName] = new CachedFile(fileInfo.Length, readOnlyDictionary);
		return readOnlyDictionary;
	}
}
