using System;
using System.Runtime.CompilerServices;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// One game process in a multiplayer scenario. Index 0 hosts.
/// </summary>
/// <param name="Index">Position on the `players` line.</param>
/// <param name="CharacterId">The character id entry, such as IRONCLAD.</param>
public sealed record ScenarioPeer(int Index, string CharacterId)
{
	public bool IsHost => Index == 0;

	/// <summary>The name a script uses for this peer: host, client1, client2, client3.</summary>
	public string Name => NameFor(Index);

	/// <summary>
	/// The net id this peer plays as. ENet hosts are always 1, and a client keeps its id for the whole script so a
	/// reloaded save still names it.
	/// </summary>
	public ulong NetId
	{
		get
		{
			if (!IsHost)
			{
				return (ulong)Index * 1000uL;
			}
			return 1uL;
		}
	}

	public const int minPeers = 2;

	public const int maxPeers = 4;

	/// <summary>The prefix every peer's lines may use instead of a name.</summary>
	public const string allPrefix = "all";

	private const string _hostName = "host";

	private const string _clientName = "client";

	public static string NameFor(int index)
	{
		if (index != 0)
		{
			return $"{"client"}{index}";
		}
		return "host";
	}

	/// <summary>
	/// The peer index a name refers to, or null. `client` is short for `client1`.
	/// </summary>
	public static int? IndexOf(string name)
	{
		if (name.Equals("host", StringComparison.OrdinalIgnoreCase))
		{
			return 0;
		}
		if (name.Equals("client", StringComparison.OrdinalIgnoreCase))
		{
			return 1;
		}
		for (int i = 1; i < 4; i++)
		{
			if (name.Equals(NameFor(i), StringComparison.OrdinalIgnoreCase))
			{
				return i;
			}
		}
		return null;
	}

	[CompilerGenerated]
	private ScenarioPeer(ScenarioPeer original)
	{
		Index = original.Index;
		CharacterId = original.CharacterId;
	}
}
