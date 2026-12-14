using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace MegaCrit.Sts2.Core.Entities.RestSite;

public class RestoreRestSiteOption : RestSiteOption
{
	private int _hpBeforeSelection;

	public override string OptionId => "RESTORE";

	public override IEnumerable<string> AssetPaths
	{
		get
		{
			List<string> list = new List<string>();
			list.AddRange(base.AssetPaths);
			list.AddRange(NWuppyReviveVfx.AssetPaths);
			return new _003C_003Ez__ReadOnlyList<string>(list);
		}
	}

	public override bool IsEnabled
	{
		get
		{
			Wuppy wuppy = base.Owner.Relics.OfType<Wuppy>().FirstOrDefault();
			if (wuppy == null)
			{
				return false;
			}
			return wuppy.CurrentHp < wuppy.MaxHp;
		}
	}

	public RestoreRestSiteOption(Player owner)
		: base(owner)
	{
	}

	public override Task<bool> OnSelect()
	{
		foreach (RelicModel relic in base.Owner.Relics)
		{
			if (relic is Wuppy wuppy)
			{
				_hpBeforeSelection = wuppy.CurrentHp;
				wuppy.CurrentHp = wuppy.MaxHp;
			}
		}
		return Task.FromResult(result: true);
	}

	public override async Task DoLocalPostSelectVfx(CancellationToken ct = default(CancellationToken))
	{
		base.Owner.Relics.OfType<Wuppy>().FirstOrDefault()?.Flash();
		if (_hpBeforeSelection == 0)
		{
			NWuppyReviveVfx nWuppyReviveVfx = NWuppyReviveVfx.ShowScreen();
			await nWuppyReviveVfx.PlayAnimation();
			await Cmd.Wait(0.25f, ct);
		}
	}

	public override Task DoRemotePostSelectVfx()
	{
		NRestSiteCharacter nRestSiteCharacter = NRestSiteRoom.Instance?.Characters.First((NRestSiteCharacter c) => c.Player == base.Owner);
		NRelicFlashVfx nRelicFlashVfx = NRelicFlashVfx.Create(ModelDb.Relic<Wuppy>());
		if (nRelicFlashVfx == null)
		{
			return Task.CompletedTask;
		}
		nRestSiteCharacter?.AddChildSafely(nRelicFlashVfx);
		nRelicFlashVfx.Position = Vector2.Zero;
		return Task.CompletedTask;
	}
}
