using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

internal sealed class GourdReplyPolicy : IGourdReplyPolicy
{
    public string Compose(int drinkLeft) => CombatText.Format("ability.remaining", drinkLeft);
}
