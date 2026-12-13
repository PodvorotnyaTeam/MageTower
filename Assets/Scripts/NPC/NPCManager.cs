using System.Collections.Generic;
using UnityEngine;

public class NPCManager : MonoBehaviour
{
    public static NPCManager Instance;

    [SerializeField] private GameObject npcPrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Transform counterPoint;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private QuestData testQuest;
    [SerializeField] private QuestData firstDayExtra;

    private readonly Queue<QuestData> returns = new();
    private QuestData visitorOrder;
    private NPCController visitor;
    private bool returnVisit;
    private QuestData pendingNextQuest;
    private int deferredDay;
    private readonly List<string> deferredOrders = new();

    private QuestData WorkshopOrder => testQuest != null && testQuest.nextQuest != null &&
        testQuest.nextQuest.IsScheduled ? testQuest.nextQuest : null;
    private QuestManager Quests => QuestManager.Instance;
    private TimeManager Clock => TimeManager.Instance;

    public bool IsWorkshopDay => WorkshopOrder != null && Clock != null && Quests != null &&
        Quests.completedQuests.Exists(q => q.data == testQuest && Clock.Workday > Mathf.Max(1, q.completedDay));
    public bool IsWorkshopOrder(QuestData quest) => WorkshopOrder != null &&
        (quest == WorkshopOrder || quest == WorkshopOrder.extraOrder);
    public IEnumerable<QuestData> BoardOrders()
    {
        if (Quests == null || Clock == null)
            yield break;

        if (IsWorkshopDay)
        {
            yield return WorkshopOrder;
            if (WorkshopOrder.extraOrder != null)
                yield return WorkshopOrder.extraOrder;
        }
        else if (firstDayExtra != null && testQuest != null && Quests.IsQuestCompleted(testQuest.id))
        {
            yield return firstDayExtra;
        }
    }

    public bool CanAcceptBoardOrder(QuestData order)
    {
        foreach (QuestData offered in BoardOrders())
            if (offered == order)
                return CanOffer(order);
        return false;
    }

    public bool AcceptBoardOrder(QuestData order) =>
        CanAcceptBoardOrder(order) && AcceptOrder(order, null);
    public string CounterPrompt => visitorOrder != null && visitor != null && visitor.CanInteract() &&
        visitorOrder.IsScheduled && !returnVisit
        ? $"{visitorOrder.customerName} ждёт у стойки. E — поговорить."
        : null;

    private void Awake() => Instance = this;

    private void Start()
    {
        GameEvents.OnQuestTurnedIn += HandleQuestTurnedIn;
        if (Quests != null)
            Quests.OnQuestReadyToTurnIn += HandleQuestReady;
        if (!SaveSystem.PendingLoad)
            EnsureFirstOrderVisitor();
    }

    private void OnDestroy()
    {
        GameEvents.OnQuestTurnedIn -= HandleQuestTurnedIn;
        if (Quests != null)
            Quests.OnQuestReadyToTurnIn -= HandleQuestReady;
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (Quests == null || SaveSystem.PendingLoad)
            return;

        if (visitor != null)
        {
            if (visitorOrder != null && visitorOrder.IsScheduled && !CanVisit(visitorOrder, returnVisit) &&
                visitor.CurrentState != NPCState.Leaving)
                visitor.Leave();
            return;
        }

        while (returns.Count != 0)
        {
            QuestData order = returns.Dequeue();
            if (Quests.CanTurnIn(order.id) && CanVisit(order, true))
            {
                SpawnNPC(order, true);
                return;
            }
        }

        EnsureFirstOrderVisitor();
    }

    private bool CanOffer(QuestData order) => order != null && CanVisit(order, false) &&
        !Quests.HasQuest(order.id) && !Quests.IsQuestCompleted(order.id) &&
        !Quests.failedOrders.Exists(quest => quest.data == order && quest.completedDay == Clock.Workday);

    private bool CanVisit(QuestData order, bool returning)
    {
        if (!order.IsScheduled)
            return true;
        if (Clock == null || Clock.CurrentHour < order.offerHour || Clock.CurrentHour >= order.deadlineHour)
            return false;
        if (returning)
            return Quests.CanTurnIn(order.id);
        return deferredDay != Clock.CurrentDay || !deferredOrders.Contains(order.id);
    }

    public bool AcceptOrder(QuestData order, PlayerInteractor interactor)
    {
        if (order == null || Quests == null || Quests.HasQuest(order.id) ||
            Quests.IsQuestCompleted(order.id) || order.IsScheduled && !CanOffer(order))
            return false;

        Quests.AddQuest(order);
        if (visitor != null && visitorOrder == order && !returnVisit)
            visitor.Leave();
        GameEvents.OnNPCInteracted?.Invoke(order.id);

        QuestInstance active = Quests.activeQuests.Find(q => q.data == order);
        GameObject issued = QuestItemHandIn.RestoreCustomerItem(active, null);
        if (issued != null && interactor != null && interactor.HeldObject == null &&
            issued.TryGetComponent(out IGrabbable grabbable))
        {
            issued.transform.position = interactor.holdPoint.position;
            interactor.Grab(grabbable);
        }
        return true;
    }

    public void Defer(QuestData order)
    {
        if (Clock == null || !order.IsScheduled || order == testQuest)
            return;
        if (deferredDay != Clock.CurrentDay)
        {
            deferredDay = Clock.CurrentDay;
            deferredOrders.Clear();
        }
        if (!deferredOrders.Contains(order.id))
            deferredOrders.Add(order.id);
    }

    public void CaptureSchedule(SaveData save)
    {
        save.deferredOrderDay = deferredDay;
        save.deferredOrders.AddRange(deferredOrders);
    }

    public void RestoreSchedule(SaveData save)
    {
        deferredDay = save.deferredOrderDay;
        deferredOrders.Clear();
        deferredOrders.AddRange(save.deferredOrders);
        foreach (QuestInstance quest in Quests.activeQuests)
            if (quest.readyToTurnIn)
                RequestReturn(quest.data);
        EnsureFirstOrderVisitor();
    }

    public void EnsureFirstOrderVisitor()
    {
        if (testQuest == null || visitor != null || Quests == null ||
            Quests.HasQuest(testQuest.id) || Quests.IsQuestCompleted(testQuest.id) ||
            !CanOffer(testQuest))
            return;
        SpawnNPC(testQuest);
    }

    public GameObject SpawnNPC() => SpawnNPC(null);

    public GameObject SpawnNPC(QuestData quest) => SpawnNPC(quest, false);

    private GameObject SpawnNPC(QuestData quest, bool returning)
    {
        if (visitor != null)
            return null;
        if (npcPrefab == null || spawnPoint == null || counterPoint == null || exitPoint == null)
        {
            Debug.LogError("NPCManager needs a visitor prefab and all three route points.");
            return null;
        }

        GameObject instance = Instantiate(npcPrefab, spawnPoint.position, spawnPoint.rotation);
        if (!instance.TryGetComponent(out NPCController controller) || !instance.TryGetComponent(out NPCQuest npcQuest))
        {
            Debug.LogError("The visitor prefab needs NPCController and NPCQuest.");
            Destroy(instance);
            return null;
        }
        if (quest != null)
            npcQuest.Initialize(quest);
        controller.Initialize(counterPoint, exitPoint);
        controller.StartVisit();
        visitor = controller;
        visitorOrder = quest;
        returnVisit = returning;
        return instance;
    }

    public void RequestReturn(QuestData order)
    {
        if (returns.Contains(order) || visitor != null && returnVisit && visitorOrder == order)
            return;
        returns.Enqueue(order);
        if (visitor != null && !returnVisit && visitor.CurrentState != NPCState.Leaving)
            visitor.Leave();
    }

    private void HandleQuestReady(QuestInstance quest) => RequestReturn(quest.data);

    private void HandleQuestTurnedIn(string questId)
    {
        QuestData next = Quests.completedQuests.Find(q => q.data.id == questId)?.data.nextQuest;
        if (next == null || next.IsScheduled)
            return;
        pendingNextQuest = next;
        Invoke(nameof(SpawnPendingQuest), 4f);
    }

    private void SpawnPendingQuest()
    {
        if (visitor != null)
        {
            Invoke(nameof(SpawnPendingQuest), 1f);
            return;
        }
        SpawnNPC(pendingNextQuest);
        pendingNextQuest = null;
    }
}
