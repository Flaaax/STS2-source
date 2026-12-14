namespace MegaCrit.Sts2.Core.Modding;

/// <summary>
/// The loader puts a mod's manifest id into file paths, so an id that is a path of its own could point outside the
/// mod's folder. The Workshop review (PRG-6562) rejects uploads on the same rule, except that it only notes an empty id.
/// </summary>
internal static class ModIdValidator
{
	/// <summary>
	/// False if <paramref name="id" /> is null or empty, is exactly "." or "..", or contains '/', '\', ':' or a
	/// control character. Spaces and non-ASCII letters are fine; published mods use both.
	/// </summary>
	internal static bool IsValid(string? id)
	{
		if (string.IsNullOrEmpty(id) || id == "." || id == "..")
		{
			return false;
		}
		foreach (char c in id)
		{
			if (c == '/' || c == '\\' || c == ':' || char.IsControl(c))
			{
				return false;
			}
		}
		return true;
	}
}
