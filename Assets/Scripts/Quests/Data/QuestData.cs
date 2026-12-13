using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "QuestData", menuName = "Quests/Quest")]
public class QuestData : ScriptableObject
{
    public string id;
    public string title;
    public string description;

    public QuestType type;

    public List<QuestObjectiveData> objectives = new();

    public FactionData faction;

    public int reputationReward;
    public int reputationPenalty;
    public int rewardGold;

    public float timeLimit;

    [Header("Scheduled workshop order")]
    [Range(0, 23)] public int offerHour;
    [Range(0, 23)] public int deadlineHour;
    public GameObject customerItem;
    public QuestData extraOrder;
    public string customerName;
    [TextArea] public string workshopInstructions;
    public bool IsScheduled => deadlineHour > offerHour;

    public List<string> requiredFlags;

    [Tooltip("Quest that arrives with a new visitor after this one is handed in. Optional.")]
    public QuestData nextQuest;
}
