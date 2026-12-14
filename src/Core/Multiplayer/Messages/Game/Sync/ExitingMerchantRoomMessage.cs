using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;

/// <summary>
/// Sent when a player starts leaving a merchant room. A player stops purchasing before sending this, and messages from
/// one sender arrive in order, so once every player's message has arrived no more purchases can arrive for that room.
/// </summary>
public struct ExitingMerchantRoomMessage : INetMessage, IPacketSerializable, IRunLocationTargetedMessage
{
	public bool ShouldBroadcast => true;

	public NetTransferMode Mode => NetTransferMode.Reliable;

	public LogLevel LogLevel => LogLevel.VeryDebug;

	public bool ShouldBuffer => true;

	public RunLocation Location { get; set; }

	public void Serialize(PacketWriter writer)
	{
		writer.Write(Location);
	}

	public void Deserialize(PacketReader reader)
	{
		Location = reader.Read<RunLocation>();
	}
}
