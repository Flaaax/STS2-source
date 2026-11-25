namespace MegaCrit.Sts2.Core.Entities.Creatures;

public record struct HpLossResult
{
	public int hpLost;

	public bool killed;

	public int overkillAmount;
}
