using UnityEngine;

public class NPCQuest : MonoBehaviour, IInteractable
{
    [SerializeField] private QuestData quest;

    public void Initialize(QuestData questData) => quest = questData;
    public bool CanInteract(PlayerInteractor interactor) => quest != null &&
        GetComponent<NPCController>().CanInteract();

    public void Interact(PlayerInteractor interactor)
    {
        if (!CanInteract(interactor))
            return;

        var quests = QuestManager.Instance;
        var visitor = GetComponent<NPCController>();
        if (quests.IsQuestCompleted(quest.id))
            return;

        QuestInstance active = quests.activeQuests.Find(q => q.data == quest);
        if (active != null)
        {
            if (active.dueAt > 0 && TimeManager.Instance.AbsoluteMinute >= active.dueAt)
                return;
            if (quests.CanTurnIn(quest.id) && quests.TurnInQuest(quest.id, interactor?.transform))
            {
                visitor.Leave();
                GameEvents.OnQuestTurnedIn?.Invoke(quest.id);
            }
            else
                FindFirstObjectByType<QuestTextUI>()?.ShowStatus("Принеси готовый предмет к посетителю.");
            return;
        }

        NPCManager.Instance.AcceptOrder(quest, interactor);
    }

    public void Defer()
    {
        if (!CanInteract(null) || !NPCManager.Instance.IsWorkshopOrder(quest) ||
            QuestManager.Instance.HasQuest(quest.id))
            return;
        NPCManager.Instance.Defer(quest);
        GetComponent<NPCController>().Leave();
        FindFirstObjectByType<QuestTextUI>()?.ShowStatus("Заказ отложен до завтра.");
    }
}
