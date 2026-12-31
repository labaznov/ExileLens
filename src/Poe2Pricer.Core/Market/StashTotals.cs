namespace Poe2Pricer.Core.Market;

// Value of the visible stacks on this tab, using the same snapshot as the unit labels.
internal static class StashTotals
{
    internal static Label? Footer(StashSlot[] slots, PriceBook book, decimal threshold, StashTabWindow tab)
    {
        if (slots.Length == 0)
            return null;
        decimal total = 0, above = 0;
        bool partial = false;
        foreach (var slot in slots)
        {
            if (!slot.Present)
                continue;
            if (slot.Covered || slot.Count is not (> 0 and var count) || slot.Name is null
                || book.Find(slot.Name) is not { Divine: > 0 } price)
            {
                partial = true;
                continue;
            }
            decimal value = count * price.Divine;
            total += value;
            if (price.Exalted > threshold)
                above += value;
        }
        if (partial && total == 0)
            return null;
        var bounds = new Box(tab.OffsetX + 40, Math.Max(tab.OffsetY + 966, slots.Max(s => s.Bounds.Bottom) + 6), 810, 34);
        var title = Texts.Get(partial ? "StashPartial" : "StashTotal");
        var caption = Texts.Get("StashAmounts", title, total, threshold, above);
        return new(bounds, null, null, "div", Tier.Normal, false, AlignRight: true, Caption: caption);
    }
}
