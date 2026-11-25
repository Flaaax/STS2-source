using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace MegaCrit.Sts2.Core.GameActions;

public struct NetPickRelicAction : INetAction, IPacketSerializable
{
	public int? relicIndex;

	public int roundIndex;

	public GameAction ToGameAction(Player player)
	{
		return new PickRelicAction(player, relicIndex, roundIndex);
	}

	public void Serialize(PacketWriter writer)
	{
		writer.WriteBool(relicIndex.HasValue);
		if (relicIndex.HasValue)
		{
			writer.WriteInt(relicIndex.Value, 8);
		}
		writer.WriteInt(roundIndex, 8);
	}

	public void Deserialize(PacketReader reader)
	{
		if (reader.ReadBool())
		{
			relicIndex = reader.ReadInt(8);
		}
		roundIndex = reader.ReadInt(8);
	}

	public override string ToString()
	{
		return $"{"NetPickRelicAction"} index: {relicIndex} rounds: {roundIndex}";
	}
}
