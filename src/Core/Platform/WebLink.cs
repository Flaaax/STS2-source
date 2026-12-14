using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace MegaCrit.Sts2.Core.Platform;

/// <summary>
/// An https address that is safe to hand to the OS or the Steam overlay. The only way to get one is
/// <see cref="M:MegaCrit.Sts2.Core.Platform.WebLink.TryParse(System.String,MegaCrit.Sts2.Core.Platform.WebLink@)" />, so code that takes a WebLink can't be handed an unchecked string.
/// </summary>
/// <remarks>
/// On Windows, <c>OS.ShellOpen</c> is a bare <c>ShellExecuteW</c>, which runs an exe path instead of opening it.
/// Only https is accepted, not <c>steam://</c>: every Steam page has an https address, and other steam:// commands
/// start games or change what's installed.
/// On macOS, <c>OS.ShellOpen</c> opens anything NSURL can't parse as a file:// URL, so only ASCII RFC 3986 passes.
/// </remarks>
internal sealed class WebLink
{
	/// <summary>
	/// The normalised address. Pass this on rather than the caller's string: it has no leading whitespace and
	/// quotes and spaces are percent-encoded.
	/// </summary>
	public string AbsoluteUri { get; }

	private WebLink(Uri uri)
	{
		AbsoluteUri = uri.AbsoluteUri;
	}

	public static bool TryParse(string? url, [NotNullWhen(true)] out WebLink? link)
	{
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri result) && result.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(result.Host) && Uri.IsWellFormedUriString(result.AbsoluteUri, UriKind.Absolute) && Ascii.IsValid(result.AbsoluteUri))
		{
			link = new WebLink(result);
			return true;
		}
		link = null;
		return false;
	}

	public override string ToString()
	{
		return AbsoluteUri;
	}
}
