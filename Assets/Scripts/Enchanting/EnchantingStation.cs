using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class EnchantingStation : MonoBehaviour, IInteractable
{
    [SerializeField] private List<EnchantSynergyData> synergies = new();
    private readonly HashSet<Collider> contacts = new();
    private RuneItem blank;
    private Stencil stencil;
    private EnchantSymbolData engravedSymbol;
    private EnchantableItem mountedItem;
    private float quality;
    private Vector2[] outline;
    private int checkpoint;
    private bool stroke;
    private Vector2 previous;
    private float distance;
    private float accurateDistance;
    private static EnchantingStation activeStation;

    public static bool IsTracing => activeStation != null;
    public IReadOnlyList<EnchantSynergyData> Synergies => synergies;

    private void OnDisable()
    {
        if (activeStation == this)
            activeStation = null;
    }

    private void OnTriggerEnter(Collider other) => contacts.Add(other);
    private void OnTriggerExit(Collider other) => contacts.Remove(other);

    private T FindOnTable<T>() where T : Component
    {
        contacts.RemoveWhere(c => c == null || !c.enabled || !c.gameObject.activeInHierarchy);
        foreach (Collider collider in contacts)
        {
            T part = collider.GetComponentInParent<T>();
            if (part != null)
                return part;
        }
        return null;
    }

    private bool OnTable(Component part)
    {
        foreach (Collider collider in contacts)
            if (part != null && collider != null && collider.enabled && collider.gameObject.activeInHierarchy &&
                collider.transform.IsChildOf(part.transform))
                return true;
        return false;
    }

    public bool PlaceHeld(PlayerInteractor interactor)
    {
        GameObject held = interactor.HeldObject.gameObject;
        Vector3 slot;
        if (held.TryGetComponent<Stencil>(out _))
            slot = new Vector3(-.57f, 1f, .12f);
        else if (held.TryGetComponent<RuneItem>(out _))
            slot = new Vector3(-.19f, 1f, .12f);
        else if (held.TryGetComponent<EnchantableItem>(out _))
            slot = new Vector3(.39f, .99f, 0f);
        else
            return false;

        if (!IsUnlocked)
        {
            Status("Стол откроется наутро после сдачи первого зелья.");
            return true;
        }

        interactor.ReleaseHeld();
        Rigidbody body = held.GetComponent<Rigidbody>();
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = transform.TransformPoint(slot);
        body.rotation = transform.rotation;
        return true;
    }

    public void Interact(PlayerInteractor interactor)
    {
        if (IsTracing)
            return;
        if (!IsUnlocked)
        {
            Status("Стол откроется наутро после сдачи первого зелья.");
            return;
        }

        if (engravedSymbol != null && !OnTable(blank))
            ClearRune();

        if (engravedSymbol == null)
        {
            blank = FindOnTable<RuneItem>();
            stencil = FindOnTable<Stencil>();
            if (blank == null || blank.rune == null || stencil == null || stencil.symbol == null)
            {
                Status("Положи на стол трафарет и заготовку руны. Нажми E, глядя на край стола.");
                return;
            }
            BeginTrace(stencil.symbol.id);
            return;
        }

        if (!OnTable(mountedItem))
            mountedItem = null;
        if (mountedItem == null)
        {
            EnchantableItem item = FindOnTable<EnchantableItem>();
            if (item == null || item.FreeSlots <= 0)
            {
                Status("Руна готова. Положи на стол предмет со свободным слотом.");
                return;
            }
            mountedItem = item;
            Rigidbody body = blank.GetComponent<Rigidbody>();
            body.position = item.transform.position + Vector3.up * .10f;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            Status("Руна вставлена. Наведи прицел на флакон маны и нажми E. Забери меч, чтобы снять руну.");
            return;
        }

        Status("Руна вставлена. Закрепи её раствором из флакона на столе.");
    }

    public void SealRune()
    {
        if (engravedSymbol == null || !OnTable(blank) || !OnTable(mountedItem))
        {
            Status("Сначала выгравируй руну и вставь её в предмет.");
            return;
        }

        if (!EnchantingService.TryApply(mountedItem, blank.rune, engravedSymbol, quality))
            return;

        var effects = new List<string>();
        foreach (var effect in EnchantingService.Evaluate(mountedItem, synergies))
            effects.Add($"{EffectName(effect.Key)} {effect.Value:0.##}");
        Status($"Руна закреплена. Эффекты — {string.Join(", ", effects)}.");
        contacts.RemoveWhere(c => c != null && c.transform.IsChildOf(blank.transform));
        Destroy(blank.gameObject);
        ClearRune();
    }

    private void ClearRune()
    {
        engravedSymbol = null;
        mountedItem = null;
        blank = null;
    }

    private static void Status(string message) => FindFirstObjectByType<QuestTextUI>()?.ShowStatus(message);
    private static bool IsUnlocked => NPCManager.Instance == null || NPCManager.Instance.IsWorkshopDay;

    public static string EffectName(string id) => id switch
    {
        "fire" => "Огонь", "ice" => "Лёд", "lightning" => "Молния", "steam" => "Пар", _ => id
    };

    private void BeginTrace(string id)
    {
        outline = id switch
        {
            "ice" => new[] { new Vector2(.5f,.12f), new Vector2(.78f,.5f), new Vector2(.5f,.88f),
                new Vector2(.22f,.5f), new Vector2(.5f,.12f) },
            "lightning" => new[] { new Vector2(.65f,.14f), new Vector2(.29f,.49f), new Vector2(.67f,.49f),
                new Vector2(.35f,.86f) },
            _ => new[] { new Vector2(.26f,.75f), new Vector2(.36f,.42f), new Vector2(.47f,.54f),
                new Vector2(.61f,.18f), new Vector2(.75f,.63f), new Vector2(.65f,.82f), new Vector2(.43f,.88f),
                new Vector2(.26f,.75f) }
        };
        ResetTrace();
        activeStation = this;
    }

    private void ResetTrace()
    {
        checkpoint = 0;
        distance = accurateDistance = 0;
        stroke = false;
    }

    private void Update()
    {
        if (activeStation != this)
            return;
        if ((Keyboard.current?.escapeKey.wasPressedThisFrame ?? false) || !OnTable(blank) || !OnTable(stencil))
        {
            activeStation = null;
            return;
        }
        if (Keyboard.current?.rKey.wasPressedThisFrame ?? false)
            ResetTrace();

        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.isPressed)
        {
            stroke = false;
            return;
        }

        Rect face = TraceFace();
        Vector2 cursor = mouse.position.ReadValue();
        Trace(new Vector2((cursor.x - face.x) / face.width, (Screen.height - cursor.y - face.y) / face.height));
    }

    private void Trace(Vector2 point)
    {
        const float tolerance = .055f;
        if (!stroke)
        {
            if (Vector2.Distance(point, outline[Mathf.Max(0, checkpoint - 1)]) > tolerance)
                return;
            stroke = true;
            previous = point;
            checkpoint = Mathf.Max(1, checkpoint);
            return;
        }

        float length = Vector2.Distance(previous, point);
        int samples = Mathf.Clamp(Mathf.CeilToInt(length / .02f), 1, 150);
        for (int i = 1; i <= samples; i++)
        {
            Vector2 sample = Vector2.Lerp(previous, point, (float)i / samples);
            Vector2 start = outline[checkpoint - 1];
            Vector2 segment = outline[checkpoint] - start;
            float along = Mathf.Clamp01(Vector2.Dot(sample - start, segment) / segment.sqrMagnitude);
            distance += length / samples;
            if (Vector2.Distance(sample, start + along * segment) <= tolerance)
                accurateDistance += length / samples;
            if (Vector2.Distance(sample, outline[checkpoint]) > tolerance)
                continue;

            if (++checkpoint == outline.Length)
            {
                quality = Mathf.Lerp(.25f, 1f, accurateDistance / Mathf.Max(.001f, distance));
                engravedSymbol = stencil.symbol;
                activeStation = null;
                string finish = quality >= .8f ? "ровная" : "неровная";
                Status($"Руна готова ({finish}). Положи предмет на стол, затем нажми E, чтобы вставить руну.");
                return;
            }
        }
        previous = point;
    }

    private static Rect TraceFace()
    {
        float size = Mathf.Min(Screen.width * .72f, Screen.height * .64f);
        return new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size);
    }

    private void OnGUI()
    {
        if (activeStation != this || Event.current.type != EventType.Repaint)
            return;
        Rect face = TraceFace();
        Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(.035f, .026f, .022f, .95f));
        Fill(face, new Color(.23f, .19f, .15f));
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Clamp(Screen.height / 34, 15, 26)
        };
        GUI.Label(new Rect(0, face.y - 44, Screen.width, 40),
            $"Гравировка · {EffectName(stencil.symbol.effectID)}", style);
        GUI.Label(new Rect(0, face.yMax + 6, Screen.width, 34),
            "Зажми ЛКМ на белой точке · веди к золотой · R заново · Esc выйти", style);

        Color gold = new Color(1f, .74f, .36f);
        for (int i = 1; i < outline.Length; i++)
        {
            Vector2 from = face.position + outline[i - 1] * face.width;
            Vector2 direction = (outline[i] - outline[i - 1]) * face.width;
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, from);
            Fill(new Rect(from.x, from.y - 3, direction.magnitude, 6), i < checkpoint ? gold : new Color(.49f, .40f, .28f));
            GUI.matrix = matrix;
        }
        Vector2 target = face.position + outline[Mathf.Max(1, checkpoint)] * face.width;
        Fill(new Rect(target.x - 6, target.y - 6, 12, 12), gold);
        if (!stroke)
        {
            Vector2 start = face.position + outline[Mathf.Max(0, checkpoint - 1)] * face.width;
            Fill(new Rect(start.x - 7, start.y - 7, 14, 14), Color.white);
        }
    }

    private static void Fill(Rect area, Color color)
    {
        Color previousColor = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = previousColor;
    }
}
