using System;
using System.Linq;

namespace Felix.Core.Adventure
{
    public sealed partial class TrialCharacter
    {
        public int MaxPurchase(string id)
        {
            if (Growth?.Offer(id) is not { } offer || offer.buy <= 0) return 0;
            var definition = rules.Items[id];
            int space = (Inventory.Capacity - Inventory.Bag.Count) * definition.StackLimit;
            if (definition.Slot == TrialSlot.None)
                space += Inventory.Bag.Where(item => item.DefinitionId == id).Sum(item => definition.StackLimit - item.Count);
            return Math.Min(Gold / offer.buy, definition.Slot == TrialSlot.None ? space : Math.Min(1, space));
        }

        public GrowthResult BuyQuantity(string id, int count)
        {
            if (count == 1) return Buy(id);
            if (Growth?.Offer(id) is not { } offer || count < 1) return GrowthResult.Invalid;
            var definition = rules.Items[id];
            if (definition.Slot != TrialSlot.None) return GrowthResult.Invalid;
            if ((long)count * offer.buy > Gold) return GrowthResult.Gold;
            return Exchange(count * offer.buy, "", 0, new TrialItem(id, count), () => { });
        }

        public GrowthResult SellQuantity(int index, TrialItem expected, int count)
        {
            if (count == 1) return Sell(index, expected);
            if (Growth == null || index < 0 || index >= Inventory.Bag.Count ||
                !Inventory.Bag[index].Equals(expected) || count <= 0 || count > expected.Count) return GrowthResult.Invalid;
            int price = SalePrice(expected);
            long value = (long)price * count;
            if (price <= 0 || value > int.MaxValue - Gold) return GrowthResult.Invalid;
            return Inventory.TryTrade(next => next.Remove(index, count), () => Gold += (int)value)
                ? GrowthResult.Success : GrowthResult.Invalid;
        }
    }
}
