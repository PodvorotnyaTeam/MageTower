using System.Linq;
using UnityEngine;

/// <summary>
/// Connects the alchemy system with the quest system without making either
/// system depend on the other one directly.
/// </summary>
public class QuestCraftingBridge : MonoBehaviour
{
    [SerializeField] private bool autoSpawnReturnNpc = true;
    [SerializeField] private bool enforceTimeLimit = true;

    private QuestManager questManager;

    private void OnEnable()
    {
        GameEvents.OnPotionCrafted += HandlePotionCrafted;
        GameEvents.OnItemEnchanted += HandleItemEnchanted;
    }

    private void Start()
    {
        questManager = QuestManager.Instance;

        if (questManager == null)
            Debug.LogError("QuestCraftingBridge: QuestManager.Instance is null.");
    }

    private void OnDisable()
    {
        GameEvents.OnPotionCrafted -= HandlePotionCrafted;
        GameEvents.OnItemEnchanted -= HandleItemEnchanted;
    }

    private void Update() => ExpireOrders();

    public void ExpireOrders() => ExpireOrders(false);

    public void CloseShift() => ExpireOrders(true);

    private void ExpireOrders(bool closingShift)
    {
        if (questManager == null)
            questManager = QuestManager.Instance;

        if (!enforceTimeLimit || questManager == null)
            return;

        foreach (var quest in questManager.activeQuests.ToList())
        {
            if (quest.data == null)
                continue;

            // QuestData.timeLimit is measured in real seconds in the current
            // quest prototype (QuestInstance.startTime uses Time.time).
            bool expired = closingShift && quest.data.IsScheduled || (quest.dueAt > 0
                ? TimeManager.Instance != null && TimeManager.Instance.AbsoluteMinute >= quest.dueAt
                : quest.data.timeLimit > 0f && Time.time - quest.startTime >= quest.data.timeLimit);
            if (!expired)
                continue;

            string failedQuestID = quest.data.id;
            quest.state = QuestState.Failed;
            questManager.FailQuest(quest);
            GameEvents.OnQuestFailed?.Invoke(failedQuestID);
        }
    }

    private void HandlePotionCrafted(string potionID, int amount)
    {
        AdvanceObjectives(ObjectiveType.CraftPotion, potionID, amount);
    }

    private void HandleItemEnchanted(EnchantableItem item)
    {
        AdvanceObjectives(ObjectiveType.EnchantItem, item.ItemID, 1, item.GetComponent<QuestItem>());
    }

    private void AdvanceObjectives(ObjectiveType type, string targetID, int amount, QuestItem item = null)
    {
        if (questManager == null)
            questManager = QuestManager.Instance;

        if (questManager == null || amount <= 0 || string.IsNullOrWhiteSpace(targetID))
            return;

        foreach (var quest in questManager.activeQuests.ToList())
        {
            if (quest == null || quest.data == null)
                continue;

            bool questUpdated = false;

            foreach (var objective in quest.objectives)
            {
                if (objective.data == null ||
                    objective.data.type != type ||
                    objective.data.targetID != targetID ||
                    objective.isCompleted ||
                    (type == ObjectiveType.EnchantItem && !QuestItemHandIn.MatchesOrder(quest, item, objective.data)))
                    continue;

                objective.currentAmount = Mathf.Min(
                    objective.currentAmount + amount,
                    objective.data.requiredAmount);
                objective.isCompleted = objective.currentAmount >= objective.data.requiredAmount;
                questUpdated = true;
            }

            if (!questUpdated)
                continue;

            Debug.Log($"Quest updated: {quest.data.id} -> {targetID}");

            if (quest.readyToTurnIn || !quest.objectives.All(o => o.isCompleted))
                continue;

            quest.readyToTurnIn = true;
            Debug.Log($"Quest ready to turn in: {quest.data.id}");

            // The original NPC leaves after accepting an order. Spawn the
            // return visit when the requested potion has been crafted.
            if (autoSpawnReturnNpc && NPCManager.Instance != null)
                NPCManager.Instance.RequestReturn(quest.data);
        }
    }
}
