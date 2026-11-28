using System;
using System.Collections.Generic;

namespace ForgeOfPotentialRepair
{
    // Plan against the live inventory on the main thread, then apply the full exchange before notifying listeners.
    internal sealed class ExchangePlan
    {
        internal enum Problem { None, MissingIdol, MissingCatalyst, NoSpace }

        private readonly List<(ItemDrop.ItemData Item, int Amount)> debits = new List<(ItemDrop.ItemData, int)>();
        private readonly ItemDrop.ItemData product;
        private ItemDrop.ItemData? destination;
        internal bool Cheated => product.m_cheated;

        private ExchangePlan(ItemDrop.ItemData product) { this.product = product; }

        internal static ExchangePlan? Create(Inventory inventory, ItemDrop.ItemData idol, int idolCost,
            ItemDrop.ItemData catalyst, int catalystCost, ItemDrop.ItemData product, out Problem problem)
        {
            var items = inventory.GetAllItems();
            var plan = new ExchangePlan(product);
            if (!plan.Debit(items, idol, idolCost)) { problem = Problem.MissingIdol; return null; }
            if (!plan.Debit(items, catalyst, catalystCost)) { problem = Problem.MissingCatalyst; return null; }

            plan.destination = items.Find(item => Matches(item, product) && item.IsSameType(product)
                && item.m_cheated == product.m_cheated && item.m_stack > 0 && item.m_stack < item.m_shared.m_maxStackSize);
            if (plan.destination == null)
            {
                var emptied = plan.debits.Find(debit => debit.Item.m_stack == debit.Amount);
                if (emptied.Item != null) product.m_gridPos = emptied.Item.m_gridPos;
                else if (!FindFreeSlot(inventory, out product.m_gridPos))
                {
                    problem = Problem.NoSpace;
                    return null;
                }
            }
            problem = Problem.None;
            return plan;
        }

        private bool Debit(List<ItemDrop.ItemData> items, ItemDrop.ItemData resource, int remaining)
        {
            foreach (var item in items)
            {
                if (!Matches(item, resource) || item.m_worldLevel < product.m_worldLevel || item.m_stack <= 0) continue;
                int amount = Math.Min(item.m_stack, remaining);
                debits.Add((item, amount));
                product.m_cheated |= item.m_cheated;
                remaining -= amount;
                if (remaining == 0) return true;
            }
            return false;
        }

        private static bool Matches(ItemDrop.ItemData item, ItemDrop.ItemData template) =>
            ReferenceEquals(item.m_shared, template.m_shared)
            || (!ReferenceEquals(template.m_dropPrefab, null) && ReferenceEquals(item.m_dropPrefab, template.m_dropPrefab));

        private static bool FindFreeSlot(Inventory inventory, out Vector2i slot)
        {
            for (int y = 0; y < inventory.GetHeight(); y++)
            for (int x = 0; x < inventory.GetWidth(); x++)
            {
                if (inventory.GetItemAt(x, y) != null) continue;
                slot = new Vector2i(x, y);
                return true;
            }
            slot = default;
            return false;
        }

        internal void Commit(Inventory inventory)
        {
            var items = inventory.GetAllItems();
            foreach (var debit in debits)
            {
                debit.Item.m_stack -= debit.Amount;
                if (debit.Item.m_stack == 0) items.Remove(debit.Item);
            }
            if (destination == null) items.Add(product);
            else destination.m_stack++;
        }
    }
}
