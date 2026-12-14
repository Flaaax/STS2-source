namespace MegaCrit.Sts2.Core.AutoSlay.Scenarios;

/// <summary>A failure a monitor saw, with the message the sentinel reports.</summary>
internal readonly record struct PeerFailure(PeerFailureKind Kind, string Message);
