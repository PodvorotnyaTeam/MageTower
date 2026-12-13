using UnityEngine;

public class EnchantSupply : MonoBehaviour, IInteractable
{
    [SerializeField] private int itemId;
    [SerializeField, Min(1)] private int count = 1;
    [SerializeField] private string itemLabel;

    private int stockDay = -1;
    private int remaining;

    private static int StockDay
    {
        get
        {
            TimeManager clock = TimeManager.Instance;
            return clock == null ? 0 : clock.CurrentDay - (clock.CurrentHour < 8 ? 1 : 0);
        }
    }

    public void Interact(PlayerInteractor interactor)
    {
        if (stockDay != StockDay)
        {
            stockDay = StockDay;
            remaining = count;
        }

        if (remaining <= 0)
        {
            Show($"{itemLabel}: запас на смену закончился. Пополнение в 08:00.");
            return;
        }

        Inventory inventory = Inventory.Instance;
        if (inventory == null || inventory.GetWorldPrefab(itemId) == null)
            return;

        if (inventory.AddItemToHotbar(itemId, 1))
        {
            remaining--;
            for (int i = 0; i < inventory.HotbarSlots.Count; i++)
            {
                ItemSlot slot = inventory.HotbarSlots[i];
                if (slot.itemId != itemId || slot.payload != null)
                    continue;

                inventory.SetSelectedHotbarSlot(i);
                break;
            }
            Show($"{itemLabel} в быстром слоте. Нажми F, чтобы достать. Осталось на стенде: {remaining}.");
        }
        else if (inventory.AddItemToInventory(itemId, 1))
        {
            remaining--;
            Show($"{itemLabel} в рюкзаке. Перенеси в быстрый слот. Осталось на стенде: {remaining}.");
        }
        else
        {
            Show("Освободи место в рюкзаке или в быстрых слотах.");
        }
    }

    public void Capture(SaveData save)
    {
        if (stockDay == StockDay)
            save.enchantSupplies.Add(new EnchantSupplySave { itemId = itemId, day = stockDay, remaining = remaining });
    }

    public void Restore(SaveData save)
    {
        EnchantSupplySave entry = save.enchantSupplies?.Find(item => item.itemId == itemId);
        stockDay = entry?.day ?? -1;
        remaining = Mathf.Clamp(entry?.remaining ?? 0, 0, count);
    }

    private static void Show(string message) => FindFirstObjectByType<QuestTextUI>()?.ShowStatus(message);
}
