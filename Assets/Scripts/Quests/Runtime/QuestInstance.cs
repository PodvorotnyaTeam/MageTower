using System.Collections.Generic;
using UnityEngine;

public class QuestInstance
{
    public QuestData data;
    public List<ObjectiveInstance> objectives;
    public QuestState state;
    public float startTime;
    public bool readyToTurnIn;
    public int dueAt;
    public int completedDay;
    public string customerItemKey;
}
