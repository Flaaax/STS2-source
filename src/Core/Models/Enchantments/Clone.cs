using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;

namespace MegaCrit.Sts2.Core.Models.Enchantments;

/// <summary>
/// This enchantment is referenced by <see cref="T:MegaCrit.Sts2.Core.Entities.RestSite.CloneRestSiteOption" /> when its looking for cards to duplicate.
/// </summary>
public sealed class Clone : EnchantmentModel
{
	/// <remarks>
	/// Note that this is here instead of on the Pael's Growth relic because the enchanted card can be removed.
	/// </remarks>
	public override bool TryModifyRestSiteOptions(Player player, ICollection<RestSiteOption> options)
	{
		if (player != base.Card.Owner)
		{
			return false;
		}
		if (options.OfType<CloneRestSiteOption>().Any())
		{
			return false;
		}
		options.Add(new CloneRestSiteOption(player));
		return true;
	}
}
