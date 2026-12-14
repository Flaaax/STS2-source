namespace MegaCrit.Sts2.Core.Modding;

/// <summary>
/// A mod that the game loaded, as <see cref="M:MegaCrit.Sts2.Core.Modding.ModHelper.GetLoadedMods" /> reports it.
/// </summary>
/// <param name="Id">The id from the mod's manifest.</param>
/// <param name="Name">The display name from the manifest, if it has one.</param>
/// <param name="Version">The version string from the manifest, as written there.</param>
/// <param name="Source">Where the mod was loaded from.</param>
public sealed record LoadedModInfo(string Id, string? Name, string? Version, ModSource Source);
