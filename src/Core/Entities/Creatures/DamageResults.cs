using System.Collections.Generic;
using MegaCrit.Sts2.Core.Models;

namespace MegaCrit.Sts2.Core.Entities.Creatures;

public record struct DamageResults
{
	public required DamageResult original;

	public DamageResult? blockRedirect;

	public DamageResult? preBlockRedirect;

	public DamageResult? unblockedRedirect;

	public List<AbstractModel> beforeWuppyHpLossModifiers;

	public List<AbstractModel> beforeOstyHpLossModifiers;

	public List<AbstractModel> afterOstyHpLossModifiers;

	public List<AbstractModel> afterOstyHpLossModifiers2;

	public IEnumerable<DamageResult> AllResults()
	{
		yield return original;
		if (blockRedirect != null)
		{
			yield return blockRedirect;
		}
		if (preBlockRedirect != null)
		{
			yield return preBlockRedirect;
		}
		if (unblockedRedirect != null)
		{
			yield return unblockedRedirect;
		}
	}
}
