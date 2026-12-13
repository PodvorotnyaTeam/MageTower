using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// Temporary prototype UI for the current NPC order.
/// Attach this component to any Canvas object and assign a TMP text field.
/// </summary>
public class QuestTextUI : MonoBehaviour
{
    [SerializeField] private TMP_Text questText;
    [SerializeField] private bool showWhenThereIsNoActiveQuest = true;
    [SerializeField] private float refreshInterval = 0.2f;

    [SerializeField] private WorkshopBed workshopBed;

    private float nextRefreshTime;
    private string statusMessage = string.Empty;

    private void Start()
    {
        GameEvents.OnNPCInteracted += HandleQuestChanged;
        GameEvents.OnQuestTurnedIn += HandleQuestTurnedIn;
        GameEvents.OnQuestFailed += HandleQuestFailed;
        GameEvents.OnPotionCrafted += HandlePotionCrafted;

        Refresh();
    }

    private void OnDestroy()
    {
        GameEvents.OnNPCInteracted -= HandleQuestChanged;
        GameEvents.OnQuestTurnedIn -= HandleQuestTurnedIn;
        GameEvents.OnQuestFailed -= HandleQuestFailed;
        GameEvents.OnPotionCrafted -= HandlePotionCrafted;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefreshTime)
            return;

        nextRefreshTime = Time.unscaledTime + Mathf.Max(0.05f, refreshInterval);
        Refresh();
    }

    private void HandleQuestChanged(string questID)
    {
        statusMessage = string.Empty;
        Refresh();
    }

    private void HandleQuestTurnedIn(string questID)
    {
        statusMessage = "\u0417\u0430\u043a\u0430\u0437 \u0441\u0434\u0430\u043d";
        Refresh();
    }

    private void HandleQuestFailed(string questID)
    {
        statusMessage = "\u0417\u0430\u043a\u0430\u0437 \u043f\u0440\u043e\u0441\u0440\u043e\u0447\u0435\u043d";
        Refresh();
    }

    private void HandlePotionCrafted(string potionID, int amount)
    {
        statusMessage = potionID switch
        {
            "Heal_Potion" => "Лечебное зелье готово.",
            "Stamina_Potion" => "Зелье бодрости готово.",
            _ => $"Создано: {potionID}"
        };
        Refresh();
    }

    public void ShowStatus(string message)
    {
        statusMessage = message;
        Refresh();
    }

    private void Refresh()
    {
        if (questText == null)
            return;
        questText.enabled = !PlayerInputHandler.IsJournalOpen && !WorkshopPanel.IsOpen;

        QuestManager questManager = QuestManager.Instance;
        QuestInstance quest = questManager?.activeQuests
            .Where(q => q != null && q.data != null && q.state == QuestState.Active)
            .OrderByDescending(q => q.data.customerItem != null).FirstOrDefault();

        if (quest == null)
        {
            questText.text = showWhenThereIsNoActiveQuest
                ? GetIdleText()
                : string.Empty;

            if (!string.IsNullOrEmpty(statusMessage) && showWhenThereIsNoActiveQuest)
                questText.text += $"\n\n{statusMessage}";

            return;
        }

        string text = $"{quest.data.title}\n";

        if (!string.IsNullOrWhiteSpace(quest.data.description) && quest.data.customerItem == null)
            text += $"{quest.data.description}\n";

        bool isFirstOrder = workshopBed != null && workshopBed.IsFirstOrder(quest.data);
        if (isFirstOrder)
        {
            string instructions = quest.readyToTurnIn
                ? "Возьми зелье, подойди к посетителю и нажми E."
                : "Свари лечебное зелье. Пошаговый рецепт в журнале (J).";
            text += $"\n{instructions}\n";
        }
        else if (quest.data.customerItem != null)
        {
            text += quest.readyToTurnIn ? "Возьми светящийся меч клиента к стойке." :
                "Меч клиента ждёт у стола зачарования. Шаги работы в журнале (J).";
            text += "\n";
        }
        else if (!string.IsNullOrEmpty(quest.data.workshopInstructions))
        {
            text += quest.readyToTurnIn ? "\nОтнеси готовое зелье к стойке.\n" : "\nРецепт и шаги — в журнале (J).\n";
        }

        foreach (ObjectiveInstance objective in quest.objectives)
        {
            if (objective == null || objective.data == null)
                continue;

            string objectiveName = GetObjectiveName(objective.data.type);
            string marker = objective.isCompleted ? "[x]" : "[ ]";

            text += $"\n{marker} {objectiveName}: " +
                    $"{objective.currentAmount}/{objective.data.requiredAmount}";

            if (!isFirstOrder && objective.data.type == ObjectiveType.EnchantItem)
                text += $" ({EnchantingStation.EffectName(objective.data.requiredEffect)})";
            else if (!isFirstOrder && !quest.data.IsScheduled && !string.IsNullOrWhiteSpace(objective.data.targetID))
                text += $" ({objective.data.targetID})";
        }

        if (quest.dueAt > 0)
            text += $"\nДо {quest.data.deadlineHour:00}:00";
        else if (quest.data.timeLimit > 0f)
        {
            float remaining = Mathf.Max(
                0f,
                quest.data.timeLimit - (Time.time - quest.startTime));

            text += $"\n\n\u041e\u0441\u0442\u0430\u043b\u043e\u0441\u044c: {remaining:0.0} \u0441\u0435\u043a.";
        }

        foreach (QuestInstance other in questManager.activeQuests.Where(q => q != quest))
            text += $"\n\n{other.data.title} · {(other.readyToTurnIn ? "готов к сдаче" : "в работе")}" +
                (other.data.IsScheduled ? $" · до {other.data.deadlineHour:00}:00" : string.Empty);

        string counter = NPCManager.Instance?.CounterPrompt;
        if (!string.IsNullOrEmpty(counter))
            text += $"\n\n{counter}";
        if (!string.IsNullOrEmpty(statusMessage))
            text += $"\n\n{statusMessage}";

        questText.text = text;
    }

    private string GetIdleText()
    {
        if (workshopBed == null)
            return "\u0410\u043a\u0442\u0438\u0432\u043d\u044b\u0445 \u0437\u0430\u043a\u0430\u0437\u043e\u0432 \u043d\u0435\u0442";
        if (workshopBed.CanSleep)
            return WorkshopBed.SleepPrompt;

        if (workshopBed.HasFinishedFirstOrder)
            return "E у доски рядом со стойкой — посмотреть свободные заказы. J — журнал.";

        return WorkshopBed.OrderPrompt;
    }

    private string GetObjectiveName(ObjectiveType objectiveType)
    {
        switch (objectiveType)
        {
            case ObjectiveType.CraftPotion:
                return "\u0421\u0432\u0430\u0440\u0438\u0442\u044c \u0437\u0435\u043b\u044c\u0435";
            case ObjectiveType.EnchantItem:
                return "Зачаровать меч клиента";
            case ObjectiveType.CollectItem:
                return "\u0421\u043e\u0431\u0440\u0430\u0442\u044c \u043f\u0440\u0435\u0434\u043c\u0435\u0442\u044b";
            case ObjectiveType.TalkToNPC:
                return "\u041f\u043e\u0433\u043e\u0432\u043e\u0440\u0438\u0442\u044c \u0441 NPC";
            case ObjectiveType.GoToLocation:
                return "\u0414\u043e\u0431\u0440\u0430\u0442\u044c\u0441\u044f \u0434\u043e \u043c\u0435\u0441\u0442\u0430";
            default:
                return objectiveType.ToString();
        }
    }
}
