namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>Why a peer of a multiplayer scenario failed outside of a script line.</summary>
internal enum PeerFailureKind
{
	StateDivergence,
	CommandFailed,
	UnobservedFault,
	Disconnected
}
