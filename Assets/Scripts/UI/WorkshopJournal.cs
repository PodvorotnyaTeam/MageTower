using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class WorkshopJournal : MonoBehaviour
{
    private TMP_Text orderPage;
    private TMP_Text instructionsPage;

    private void Awake()
    {
        orderPage = MakePage("Принятые заказы", new Vector2(.043f, .065f), new Vector2(.485f, .917f));
        instructionsPage = MakePage("Как выполнить", new Vector2(.515f, .065f), new Vector2(.956f, .917f));
    }

    private void OnEnable() => Refresh();
    private void Update() => Refresh();

    private TMP_Text MakePage(string title, Vector2 min, Vector2 max)
    {
        var obj = new GameObject(title, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(transform, false);
        var paper = obj.GetComponent<Image>();
        paper.color = new Color(.83f, .75f, .59f);
        paper.raycastTarget = false;
        WorkshopPanel.Stretch(paper.rectTransform, min, max);
        var text = WorkshopPanel.CreateText(obj.transform, string.Empty, 25, new Color(.22f, .14f, .10f));
        WorkshopPanel.Stretch(text.rectTransform, Vector2.zero, Vector2.one);
        text.margin = new Vector4(20, 20, 20, 20);
        text.alignment = TextAlignmentOptions.TopLeft;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }

    private void Refresh()
    {
        QuestManager quests = QuestManager.Instance;
        if (quests == null)
            return;

        var orders = new StringBuilder("<size=125%><b>Принятые заказы</b></size>");
        var instructions = new StringBuilder("<size=125%><b>Как выполнить</b></size>");
        if (quests.activeQuests.Count == 0)
            orders.Append("\n\nСвободные заказы можно взять на доске у стойки.");
        foreach (QuestInstance quest in quests.activeQuests)
        {
            orders.Append("\n\n<b>").Append(quest.data.title).Append("</b>\n");
            if (!string.IsNullOrEmpty(quest.data.customerName))
                orders.Append(quest.data.customerName).Append(" · ");
            orders.Append(quest.readyToTurnIn ? "Готово к сдаче" : "В работе");
            if (quest.dueAt > 0)
                orders.Append($"\nДо {quest.data.deadlineHour:00}:00");
            string instruction = quest.readyToTurnIn
                ? "Готово к сдаче. Принеси предмет посетителю у стойки."
                : quest.data.id == "quest_potion_order_001" ? WorkshopBed.FirstOrderRecipe : quest.data.workshopInstructions;
            instructions.Append("\n\n<b>").Append(quest.data.title).Append("</b>\n")
                .Append(string.IsNullOrEmpty(instruction) ? quest.data.description : instruction);
        }

        orderPage.text = orders.ToString();
        instructionsPage.text = instructions.ToString();
    }
}
