using System.Linq;
using UnityEngine;

public class WorkshopBed : MonoBehaviour, IInteractable
{
    public const string SaveLayout = "tower-workshop";
    public const string OrderPrompt = "Подойди к посетителю у стойки и нажми E, чтобы взять первый заказ.";
    public const string SleepPrompt = "E у кровати — посмотреть итог смены.";
    public const string FirstOrderRecipe = "1. Закажи в книге 2 медуницы и камень маны. Забери коробку у двери доставки и открой её.\n2. Наполни котёл, зажав ПКМ и повернув ведро над чашей. Положи 3 полена в очаг и поднеси петарду.\n3. Наведи прицел на воду с ингредиентом в руках и нажми E. Когда все ингредиенты растворятся, возьми ложку и помешай зелье в котле.";

    [SerializeField] private QuestData firstOrder;
    [SerializeField] private QuestTextUI orderHud;
    public bool CanSleep => TimeManager.Instance != null &&
        (TimeManager.Instance.CurrentHour >= 18 || TimeManager.Instance.IsNight);

    public bool HasFinishedFirstOrder => firstOrder != null && QuestManager.Instance != null &&
        QuestManager.Instance.IsQuestCompleted(firstOrder.id);

    public bool IsFirstOrder(QuestData order) => firstOrder != null && order == firstOrder;

    private void OnEnable() => GameEvents.OnQuestFailed += RetryFirstOrder;

    private void OnDisable() => GameEvents.OnQuestFailed -= RetryFirstOrder;

    private void RetryFirstOrder(string orderId)
    {
        if (firstOrder != null && orderId == firstOrder.id)
            NPCManager.Instance?.EnsureFirstOrderVisitor();
    }

    public void Interact(PlayerInteractor interactor)
    {
        if (!CanSleep)
        {
            orderHud?.ShowStatus("Итог смены можно подвести с 18:00.");
            return;
        }

        QuestManager quests = QuestManager.Instance;
        if (quests == null)
            return;

        int day = TimeManager.Instance.Workday;
        var delivered = quests.completedQuests.Where(q => q.completedDay == day).ToArray();
        var failed = quests.failedOrders.Where(q => q.completedDay == day).ToArray();
        var open = quests.activeQuests.Where(q => q.data.IsScheduled).ToArray();
        int reputation = delivered.Sum(q => q.data.reputationReward) - failed.Sum(q => q.data.reputationPenalty);
        WorkshopPanel panel = WorkshopPanel.Open("Итог смены", $"День {day}  ·  Сдано {delivered.Length}  ·  Репутация {reputation:+0;-0;0}");
        if (panel == null)
            return;

        foreach (var quest in delivered)
            panel.AddRow(quest.data.title, $"Сдано  ·  Репутация +{quest.data.reputationReward}");
        foreach (var quest in failed)
            panel.AddRow(quest.data.title, $"Просрочено  ·  Репутация {(-quest.data.reputationPenalty):+0;-0;0}");
        foreach (var quest in open)
            panel.AddRow(quest.data.title, $"При завершении смены заказ закроется  ·  Репутация {(-quest.data.reputationPenalty):+0;-0;0}");
        if (delivered.Length + failed.Length + open.Length == 0)
            panel.AddRow("Сегодня заказов не было", "Утром проверь доску у стойки.");
        panel.AddAction("Завершить смену", () => Sleep(panel));
    }

    private void Sleep(WorkshopPanel panel)
    {
        panel.Close();
        FindFirstObjectByType<QuestCraftingBridge>()?.CloseShift();
        TimeManager.Instance.SleepUntilMorning();
        orderHud?.ShowStatus(SaveSystem.Save()
            ? "Наступило утро. Игра сохранена."
            : "Наступило утро. Не удалось сохранить игру.");
    }
}
