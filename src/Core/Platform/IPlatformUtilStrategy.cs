using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Multiplayer.Game;

namespace MegaCrit.Sts2.Core.Platform;

internal interface IPlatformUtilStrategy
{
	bool SupportsInviteDialog { get; }

	bool IsPlatformOverlayOpen { get; }

	string GetPlayerName(ulong playerId);

	ulong GetLocalPlayerId();

	Task<IEnumerable<ulong>> GetFriendsWithOpenLobbies();

	bool TryOpenInviteDialog(INetGameService gameService);

	/// <returns>False if the OS reported that it could not open the link.</returns>
	bool OpenUrl(WebLink link);

	void OpenVirtualKeyboard();

	void CloseVirtualKeyboard();

	PlatformBranch GetPlatformBranch();

	string? GetThreeLetterLanguageCode();

	string GetRawLanguage();

	void SetRichPresence(string token, string? playerGroup, int? groupSize);

	void SetRichPresenceValue(string key, string? value);

	void ClearRichPresence();

	SupportedWindowMode GetSupportedWindowMode();
}
