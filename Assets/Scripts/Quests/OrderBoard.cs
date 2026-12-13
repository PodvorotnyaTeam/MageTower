using System.Linq;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class OrderBoard : MonoBehaviour, IInteractable
{
    public void Interact(PlayerInteractor interactor)
    {
        NPCManager visitors = NPCManager.Instance;
        TimeManager clock = TimeManager.Instance;
        QuestManager quests = QuestManager.Instance;
        if (visitors == null || clock == null || quests == null)
            return;

        WorkshopPanel panel = WorkshopPanel.Open("Доска заказов", $"День {clock.Workday}  ·  {clock.GetTimeString()}");
        if (panel == null)
            return;

        QuestData[] offers = visitors.BoardOrders().Where(order =>
            !quests.HasQuest(order.id) && !quests.IsQuestCompleted(order.id) &&
            !quests.failedOrders.Exists(failed => failed.data == order && failed.completedDay == clock.Workday))
            .ToArray();

        foreach (QuestData order in offers)
        {
            bool available = visitors.CanAcceptBoardOrder(order);
            string status = available
                ? $"Сдать до {order.deadlineHour:00}:00  ·  Репутация +{order.reputationReward}"
                : clock.CurrentHour < order.offerHour
                    ? $"Появится в {order.offerHour:00}:00"
                    : "Приём закрыт на сегодня";
            panel.AddRow(order.title, $"{order.customerName}  ·  {status}" +
                (available && order.reputationPenalty > 0 ? $" / −{order.reputationPenalty}" : string.Empty),
                available ? "Взять заказ" : null, () =>
                {
                    if (visitors.AcceptBoardOrder(order))
                        FindFirstObjectByType<QuestTextUI>()?.ShowStatus("Заказ записан в журнал. Нажми J.");
                    panel.Close();
                });
        }

        if (offers.Length == 0)
            panel.AddRow("Свободных заказов сейчас нет", quests.activeQuests.Count > 0
                ? "Принятые заказы открываются в журнале (J)."
                : visitors.IsWorkshopDay ? "Загляни на доску утром." : "Первый заказ выдаёт лекарь у стойки.");
    }
}
