using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>
/// The peers a statement belongs to. Empty in a singleplayer script.
/// </summary>
public readonly record struct ScenarioPeerSet(int Mask)
{
	public static ScenarioPeerSet None => new ScenarioPeerSet(0);

	public bool IsEmpty => Mask == 0;

	public int Count => BitOperations.PopCount((uint)Mask);

	public IEnumerable<int> Indices
	{
		get
		{
			for (int index = 0; index < 4; index++)
			{
				if (Contains(index))
				{
					yield return index;
				}
			}
		}
	}

	public static ScenarioPeerSet Of(int index)
	{
		return new ScenarioPeerSet(1 << index);
	}

	/// <summary>The first <paramref name="count" /> peers.</summary>
	public static ScenarioPeerSet FirstN(int count)
	{
		return new ScenarioPeerSet((1 << count) - 1);
	}

	public bool Contains(int index)
	{
		return (Mask & (1 << index)) != 0;
	}

	public ScenarioPeerSet With(int index)
	{
		return new ScenarioPeerSet(Mask | (1 << index));
	}

	public ScenarioPeerSet Without(int index)
	{
		return new ScenarioPeerSet(Mask & ~(1 << index));
	}

	public override string ToString()
	{
		return string.Join(",", Indices.Select(ScenarioPeer.NameFor));
	}
}
