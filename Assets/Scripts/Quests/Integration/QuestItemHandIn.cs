using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Takes the items a quest asks for away from the player when the quest
/// is turned in.
/// </summary>
public static class QuestItemHandIn
{
    public static QuestItem FindCustomerItem(string key)
    {
        return string.IsNullOrEmpty(key) ? null :
            System.Array.Find(Object.FindObjectsByType<QuestItem>(FindObjectsSortMode.None),
                item => item.customerItemKey == key);
    }

    public static GameObject RestoreCustomerItem(QuestInstance quest, object state)
    {
        if (quest.data.customerItem == null || string.IsNullOrEmpty(quest.customerItemKey) ||
            FindCustomerItem(quest.customerItemKey) != null)
            return null;

        Inventory inventory = Inventory.Instance;
        if (inventory != null && inventory.HotbarSlots.Concat(inventory.InventorySlots).Any(slot =>
                slot.count > 0 && slot.payload is PocketState.Payload payload &&
                payload.customerItemKey == quest.customerItemKey))
            return null;

        EnchantingStation station = Object.FindFirstObjectByType<EnchantingStation>();
        if (station == null)
            return null;
        GameObject item = Object.Instantiate(quest.data.customerItem,
            station.transform.TransformPoint(new Vector3(.39f, .99f, 0f)), station.transform.rotation);
        item.GetComponent<QuestItem>().customerItemKey = quest.customerItemKey;
        PocketState.Restore(item, state);
        return item;
    }

    /// <summary>
    /// Finds every item the quest needs within radius of origin (anywhere if
    /// origin is null). If all of them are present, destroys them and returns
    /// true. If anything is missing, destroys nothing and returns false.
    /// </summary>
    public static bool TryConsume(QuestInstance quest, Transform origin, float radius)
    {
        var allItems = Object.FindObjectsByType<QuestItem>(FindObjectsSortMode.None);
        var picked = new List<QuestItem>();
        PlayerInteractor interactor = origin != null ? origin.GetComponent<PlayerInteractor>() : null;
        GameObject held = interactor?.HeldObject?.gameObject;

        foreach (var objective in quest.objectives)
        {
            if (objective.data == null || !NeedsItem(objective.data.type))
                continue;

            var matches = allItems
                .Where(item => item != null &&
                               !picked.Contains(item) &&
                               item.itemID == objective.data.targetID &&
                               MatchesOrder(quest, item, objective.data) &&
                               IsInRange(item.transform, origin, radius))
                .OrderByDescending(item => item.gameObject == held)
                .ThenBy(item => Distance(item.transform, origin))
                .Take(objective.data.requiredAmount)
                .ToList();

            if (matches.Count < objective.data.requiredAmount)
            {
                Debug.Log($"QuestItemHandIn: not enough {objective.data.targetID} for {quest.data.id} " +
                          $"({matches.Count}/{objective.data.requiredAmount})");
                return false;
            }

            picked.AddRange(matches);
        }

        foreach (var item in picked)
        {
            if (item.gameObject == held)
                interactor.ReleaseHeld();
            Object.Destroy(item.gameObject);
        }

        return true;
    }

    private static bool NeedsItem(ObjectiveType type)
    {
        return type == ObjectiveType.CraftPotion || type == ObjectiveType.EnchantItem;
    }

    // An enchanted item is only accepted if it really has the enchantment the quest asks for.
    public static bool MatchesOrder(QuestInstance quest, QuestItem item, QuestObjectiveData objective)
    {
        if (objective.type != ObjectiveType.EnchantItem)
            return true;

        return item != null && (quest.data.customerItem == null ||
                !string.IsNullOrEmpty(quest.customerItemKey) && item.customerItemKey == quest.customerItemKey) &&
               EnchantingService.ItemHasEffect(item.GetComponent<EnchantableItem>(), objective.requiredEffect);
    }

    private static bool IsInRange(Transform item, Transform origin, float radius)
    {
        return origin == null || Distance(item, origin) <= radius;
    }

    private static float Distance(Transform item, Transform origin)
    {
        return origin == null ? 0f : Vector3.Distance(item.position, origin.position);
    }
}
