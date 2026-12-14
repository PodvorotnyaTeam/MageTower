using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class CauldronState : MonoBehaviour
{
    public List<Recipes> recipes;
    public Ingridient overcookedIngridient;

    public List<GameObject> failedRecipes;

    public List<Recipes> tempRecipes = new List<Recipes>();
    private List<Recipes> sortRecipes = new List<Recipes>();

    [SerializeField]
    private List<GameObject> ingridientsInCauldron = new List<GameObject>();
    public List<int> attributesInCauldron = new List<int> { 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    [SerializeField]
    private GameObject resultPoint;
    [SerializeField]
    private CampfireMehanic campfire;
    [SerializeField]
    private Bucket_behavior bucket_Behavior;

    [Header("Ingredient intake")]
    [SerializeField] private Transform waterSurface;
    [SerializeField, Min(0.05f)] private float mouthRadius = 0.36f;
    [SerializeField, Min(0.05f)] private float maxFloatingSize = 0.19f;

    [Header("Ручное перемешивание")]
    [Tooltip("Объект ложки (если не назначен, ищется автоматически по имени Spoon)")]
    [SerializeField] private Transform spoon;
    [Tooltip("Сколько полных круговых оборотов ложкой нужно сделать в котле, чтобы сварить зелье")]
    [SerializeField, Min(0.5f)] private float requiredStirTurns = 2.5f;
    [Tooltip("Минимальная угловая скорость вращения ложки вокруг центра котла (град/сек)")]
    [SerializeField, Min(5f)] private float minStirAngularSpeed = 45f;
    [Tooltip("Минимальное расстояние от центра котла (в метрах), чтобы движение по центру не считалось кругом")]
    [SerializeField, Min(0.01f)] private float minStirOrbitRadius = 0.06f;
    [Tooltip("Минимальная непрерывная дуга в одном направлении (в градусах), чтобы отсечь колебания туда-сюда")]
    [SerializeField, Range(15f, 180f)] private float minContinuousArc = 75f;
    [Tooltip("Скорость спада прогресса перемешивания (град/сек, 0 = прогресс сохраняется)")]
    [SerializeField, Min(0f)] private float stirDecaySpeed = 0f;
    [Tooltip("Нижняя граница зоны перемешивания относительно поверхности воды")]
    [SerializeField] private float stirMinDepthOffset = -0.55f;
    [Tooltip("Верхняя граница зоны перемешивания относительно поверхности воды")]
    [SerializeField] private float stirMaxHeightOffset = 0.25f;
    [Tooltip("Радиус зоны перемешивания (0 = используется mouthRadius)")]
    [SerializeField, Min(0f)] private float stirRadius = 0f;
    [Tooltip("Если включено, перемешивание засчитывается только когда игрок держит ложку в руках")]
    [SerializeField] private bool requireHeldSpoon = false;

    public bool cauldronIsFull = false;
    public bool fireIsLit = false;
    bool isThereIngredient = false;
    private bool isBrewing = false;
    private bool IsHeated => campfire != null && campfire.state != null && campfire.state.isCampfireLit;
    public float StirProgressNormalized => requiredStirTurns > 0f ? Mathf.Clamp01(stirAngleProgress / (requiredStirTurns * 360f)) : 0f;

    private const float EntryDuration = 0.28f;
    private const float SinkDuration = 0.22f;
    private readonly List<FloatingIngredient> floatingIngredients = new();
    private int nextFloatingSlot;

    private Collider[] spoonColliders;
    private IGrabbable spoonGrabbable;
    private PlayerInteractor cachedInteractor;
    private QuestTextUI cachedQuestUI;
    private Collider activeStirCollider;
    private Vector3 lastStirPoint;
    private float stirAngleProgress;
    private int stirDirection;
    private float currentArcRun;
    private bool currentArcCredited;
    private float reversalBuffer;
    private int lastDisplayedStirPercent = -1;
    private float nextHintTime;

    private class FloatingIngredient
    {
        public IngridientStats Stats;
        public Vector3 EntryPosition;
        public Vector3 EntryScale;
        public Vector3 CenterOffset;
        public float ScaleFactor;
        public float Angle;
        public float EntryElapsed;
    }

    private void OnDisable()
    {
        isBrewing = false;
        ResetStirProgress();
        foreach (var item in floatingIngredients)
        {
            if (item.Stats != null)
                Destroy(item.Stats.gameObject);
        }
        floatingIngredients.Clear();
    }

    public void Awake()
    {
        foreach (var recipe in recipes)
        {
            tempRecipes.Add(recipe);
        }

        InitSpoon();
    }

    private void InitSpoon()
    {
        if (spoon == null)
        {
            Transform spoonTransform = transform.parent != null ? transform.parent.Find("Spoon") : null;
            if (spoonTransform == null)
            {
                GameObject[] rootObjects = gameObject.scene.GetRootGameObjects();
                foreach (var root in rootObjects)
                {
                    var transforms = root.GetComponentsInChildren<Transform>(true);
                    foreach (var t in transforms)
                    {
                        if (t.gameObject.name.Equals("Spoon", StringComparison.OrdinalIgnoreCase))
                        {
                            spoonTransform = t;
                            break;
                        }
                    }
                    if (spoonTransform != null) break;
                }
            }

            spoon = spoonTransform;
        }

        if (spoon != null)
        {
            spoonColliders = spoon.GetComponentsInChildren<Collider>(true);
            spoonGrabbable = spoon.GetComponent<IGrabbable>();
        }
    }

    public IEnumerator Coroutine()
    {
        yield return new WaitForSeconds(6);
    }

    public void Update()
    {
        bool cooking = cauldronIsFull && IsHeated;
        for (int i = 0; i < floatingIngredients.Count; i++)
        {
            var item = floatingIngredients[i];
            if (item.Stats == null || UpdateFloatingIngredient(item, cooking))
                floatingIngredients.RemoveAt(i--);
        }

        if (cooking)
        {
            for (int i = 0; i < ingridientsInCauldron.Count; i++)
            {
                var item = ingridientsInCauldron[i];
                if (item == null || CookIngredient(item.GetComponent<IngridientStats>()))
                    ingridientsInCauldron.RemoveAt(i--);
            }
        }

        UpdateManualStirring();
    }

    private string GetBrewBlockHint()
    {
        if (!cauldronIsFull)
            return "Наполни котёл водой. Зажми ПКМ и поверни ведро над чашей.";
        if (!IsHeated)
            return "Разожги очаг. Положи три полена и поднеси петарду.";
        if (floatingIngredients.Count > 0 || ingridientsInCauldron.Count > 0)
            return "Подожди, пока ингредиенты растворятся.";
        if (!isThereIngredient)
            return "Добавь ингредиенты в котёл.";
        return null;
    }

    private bool TryGetImmersedSpoonPoint(out Collider immersedCollider, out Vector3 stirPoint)
    {
        immersedCollider = null;
        stirPoint = Vector3.zero;

        if (spoon == null)
            InitSpoon();
        if (spoon == null || !spoon.gameObject.activeInHierarchy)
            return false;

        if (requireHeldSpoon)
        {
            if (cachedInteractor == null)
                cachedInteractor = FindFirstObjectByType<PlayerInteractor>();
            if (cachedInteractor == null || spoonGrabbable == null || cachedInteractor.HeldObject != spoonGrabbable)
                return false;
        }

        if (spoonColliders == null || spoonColliders.Length == 0)
            spoonColliders = spoon.GetComponentsInChildren<Collider>(true);
        if (spoonColliders == null || spoonColliders.Length == 0)
            return false;

        Vector3 center = waterSurface != null ? waterSurface.position : transform.position;
        float radius = stirRadius > 0f ? stirRadius : mouthRadius;
        float radiusSqr = radius * radius;

        Collider best = null;
        float bestDistSqr = float.MaxValue;

        for (int i = 0; i < spoonColliders.Length; i++)
        {
            Collider col = spoonColliders[i];
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                continue;

            Vector3 closest = (col is MeshCollider mc && !mc.convex)
                ? col.bounds.ClosestPoint(center)
                : col.ClosestPoint(center);

            Vector3 offset = closest - center;
            bool inside = offset.x * offset.x + offset.z * offset.z <= radiusSqr
                && offset.y >= stirMinDepthOffset
                && offset.y <= stirMaxHeightOffset;
            if (!inside)
                continue;

            if (col == activeStirCollider)
            {
                best = col;
                break;
            }

            float distSqr = (col.bounds.center - center).sqrMagnitude;
            if (distSqr < bestDistSqr)
            {
                best = col;
                bestDistSqr = distSqr;
            }
        }

        if (best == null)
            return false;

        immersedCollider = best;
        stirPoint = best.bounds.center;
        return true;
    }

    private void ResetStirArcTracking()
    {
        stirDirection = 0;
        currentArcRun = 0f;
        currentArcCredited = false;
        reversalBuffer = 0f;
    }

    private void ResetStirProgress()
    {
        stirAngleProgress = 0f;
        lastDisplayedStirPercent = -1;
        activeStirCollider = null;
        ResetStirArcTracking();
    }

    private void DecayStirProgress()
    {
        if (stirDecaySpeed > 0f && stirAngleProgress > 0f)
            stirAngleProgress = Mathf.Max(0f, stirAngleProgress - stirDecaySpeed * Time.deltaTime);
    }

    private void UpdateManualStirring()
    {
        if (isBrewing)
            return;

        if (!cauldronIsFull || !isThereIngredient)
            ResetStirProgress();

        if (!TryGetImmersedSpoonPoint(out Collider immersedCollider, out Vector3 stirPoint))
        {
            activeStirCollider = null;
            ResetStirArcTracking();
            DecayStirProgress();
            return;
        }

        if (immersedCollider != activeStirCollider)
        {
            activeStirCollider = immersedCollider;
            lastStirPoint = stirPoint;
            ResetStirArcTracking();
            return;
        }

        Vector3 center = waterSurface != null ? waterSurface.position : transform.position;
        Vector2 prevVec = new Vector2(lastStirPoint.x - center.x, lastStirPoint.z - center.z);
        Vector2 currVec = new Vector2(stirPoint.x - center.x, stirPoint.z - center.z);
        lastStirPoint = stirPoint;

        float minRadiusSqr = minStirOrbitRadius * minStirOrbitRadius;
        if (prevVec.sqrMagnitude < minRadiusSqr || currVec.sqrMagnitude < minRadiusSqr)
        {
            ResetStirArcTracking();
            DecayStirProgress();
            return;
        }

        Vector2 move2D = currVec - prevVec;
        float signedAngle = Vector2.SignedAngle(prevVec, currVec);
        float absAngle = Mathf.Abs(signedAngle);
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float angularSpeed = absAngle / dt;

        if (absAngle < 0.01f || absAngle > 90f || angularSpeed < minStirAngularSpeed || move2D.sqrMagnitude < 1e-8f)
        {
            DecayStirProgress();
            return;
        }

        Vector2 tangentDir = new Vector2(-currVec.y, currVec.x).normalized;
        float tangentialRatio = Mathf.Abs(Vector2.Dot(move2D.normalized, tangentDir));
        if (tangentialRatio < 0.4f)
            return;

        int dir = signedAngle > 0f ? 1 : -1;
        if (stirDirection == 0)
        {
            stirDirection = dir;
            currentArcRun = absAngle;
            currentArcCredited = false;
            reversalBuffer = 0f;
        }
        else if (dir == stirDirection)
        {
            reversalBuffer = 0f;
            currentArcRun += absAngle;
        }
        else
        {
            reversalBuffer += absAngle;
            if (reversalBuffer >= 15f)
            {
                stirDirection = dir;
                currentArcRun = reversalBuffer;
                currentArcCredited = false;
                reversalBuffer = 0f;
            }
            return;
        }

        if (currentArcRun < minContinuousArc)
            return;

        string hint = GetBrewBlockHint();
        if (hint != null)
        {
            if (Time.time >= nextHintTime)
            {
                nextHintTime = Time.time + 1.5f;
                ShowStatus(hint);
            }
            return;
        }

        if (!currentArcCredited)
        {
            stirAngleProgress += currentArcRun;
            currentArcCredited = true;
        }
        else
        {
            stirAngleProgress += absAngle;
        }

        float requiredDegrees = requiredStirTurns * 360f;
        int percent = Mathf.Clamp(Mathf.RoundToInt(StirProgressNormalized * 100f), 0, 100);

        if (stirAngleProgress >= requiredDegrees)
        {
            ResetStirProgress();
            ExecuteBrewResults();
        }
        else if (percent != lastDisplayedStirPercent && (lastDisplayedStirPercent < 0 || Mathf.Abs(percent - lastDisplayedStirPercent) >= 5))
        {
            lastDisplayedStirPercent = percent;
            ShowStatus($"Перемешивание: {percent}%");
        }
    }

    private void ShowStatus(string message)
    {
        if (cachedQuestUI == null)
            cachedQuestUI = FindFirstObjectByType<QuestTextUI>();
        cachedQuestUI?.ShowStatus(message);
    }

    public void OnTriggerEnter(Collider other)
    {
        if (waterSurface != null)
        {
            OnTriggerStay(other);
            return;
        }

        if (other.TryGetComponent<IngridientStats>(out _) && !ingridientsInCauldron.Contains(other.gameObject))
            ingridientsInCauldron.Add(other.gameObject);
    }

    public void OnTriggerExit(Collider other)
    {
        if (waterSurface == null)
            ingridientsInCauldron.Remove(other.gameObject);
    }

    private void OnTriggerStay(Collider other)
    {
        var body = other.attachedRigidbody;
        if (waterSurface == null || body == null || !body.useGravity)
            return;

        Vector3 offset = body.worldCenterOfMass - waterSurface.position;
        if (offset.y >= -0.23f && offset.y <= 0.76f &&
            new Vector2(offset.x, offset.z).sqrMagnitude <= mouthRadius * mouthRadius)
            DepositIngredient(body);
    }

    public bool CanDepositFromAim(Rigidbody body, Ray ray, float unobstructedDistance)
    {
        if (waterSurface == null || !cauldronIsFull || isBrewing || ray.direction.y >= 0f ||
            (body.worldCenterOfMass - waterSurface.position).sqrMagnitude > 1.6f * 1.6f)
            return false;

        var waterPlane = new Plane(Vector3.up, waterSurface.position);
        if (!waterPlane.Raycast(ray, out float distance) || distance >= unobstructedDistance)
            return false;

        return (ray.GetPoint(distance) - waterSurface.position).sqrMagnitude <= mouthRadius * mouthRadius;
    }

    public void DepositIngredient(Rigidbody body)
    {
        if (waterSurface == null || !cauldronIsFull || isBrewing || body.isKinematic ||
            !body.TryGetComponent<IngridientStats>(out var ingredient) || ingredient.ingridient == null)
            return;

        var item = body.transform;
        var bounds = new Bounds(body.worldCenterOfMass, Vector3.zero);
        foreach (var renderer in item.GetComponentsInChildren<Renderer>())
        {
            if (renderer.enabled)
                bounds.Encapsulate(renderer.bounds);
        }
        float scale = Mathf.Min(1f, maxFloatingSize / Mathf.Max(0.01f, bounds.size.magnitude));
        floatingIngredients.Add(new FloatingIngredient
        {
            Stats = ingredient,
            EntryPosition = item.position,
            EntryScale = item.localScale,
            CenterOffset = bounds.center - item.position,
            ScaleFactor = scale,
            Angle = (nextFloatingSlot++ % 100) * 2.399963f
        });

        body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        body.interpolation = RigidbodyInterpolation.None;
        body.isKinematic = true;
        body.detectCollisions = false;
    }

    private bool UpdateFloatingIngredient(FloatingIngredient item, bool cooking)
    {
        item.EntryElapsed += Time.deltaTime;
        bool atSurface = item.EntryElapsed >= EntryDuration;
        if (atSurface && cooking && CookIngredient(item.Stats))
            return true;

        float entry = Mathf.SmoothStep(0f, 1f, item.EntryElapsed / EntryDuration);
        float remaining = item.Stats.ingridient.cookingTime - item.Stats.cookingTIMER;
        float sink = atSurface && cooking ? 1f - Mathf.Clamp01(remaining / SinkDuration) : 0f;
        float angle = item.Angle + Time.time * 0.7f;
        Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (mouthRadius * 0.62f);
        offset.y = 0.024f + 0.017f * Mathf.Sin(Time.time * 5f + item.Angle) - sink * 0.12f;

        var visual = item.Stats.transform;
        float scale = Mathf.Lerp(1f, item.ScaleFactor, entry);
        visual.localScale = item.EntryScale * (scale * (1f - 0.55f * sink));
        Vector3 surfacePosition = waterSurface.position + offset - item.CenterOffset * item.ScaleFactor;
        visual.position = Vector3.Lerp(item.EntryPosition, surfacePosition, entry);
        return false;
    }

    private bool CookIngredient(IngridientStats ingredient)
    {
        ingredient.cookingTIMER += Time.deltaTime;
        if (ingredient.cookingTIMER < ingredient.ingridient.cookingTime)
            return false;

        for (int i = 0; i < attributesInCauldron.Count; i++)
        {
            attributesInCauldron[i] = Math.Clamp(
                attributesInCauldron[i] + ingredient.ingridient.attributes[i], -10, 10);
        }
        Destroy(ingredient.gameObject);
        isThereIngredient = true;
        return true;
    }

    public void RecipeMatcher()
    {
        sortRecipes = new List<Recipes>(tempRecipes);
        foreach (var recipe in sortRecipes)
        {
            for (int i = 0; i < 9; i++)
            {
                int diff = Mathf.Abs(attributesInCauldron[i] - recipe.attributes[i]);
                if (diff > recipe.maxDeviation) { tempRecipes.Remove(recipe); break; }
            }
        }
    }

    public void RarityChecker(double score, GameObject i)
    {
        if (score < 1)
        {
            i.transform.Find("Rarity/Epic").gameObject.SetActive(true);
        }
        else if (score < 2)
        {
            i.transform.Find("Rarity/Rare").gameObject.SetActive(true);
        }
    }

    private void SpawnPotionResult(Recipes recipe, double deviation)
    {
        if (recipe == null || recipe.result == null)
        {
            Debug.LogError("CauldronState: Recipe result is not assigned.");
            return;
        }

        GameObject potion = Instantiate(recipe.result, resultPoint.transform);
        RarityChecker(deviation, potion);

        // Recipes are named after their stable asset IDs (for example,
        // Heal_Potion). Quest objectives use the same ID.
        string potionID = string.IsNullOrWhiteSpace(recipe.name)
            ? recipe.nameRecipe
            : recipe.name;

        QuestItem questItem = potion.GetComponent<QuestItem>();
        if (questItem == null)
            questItem = potion.AddComponent<QuestItem>();
        questItem.itemID = potionID;

        GameEvents.OnPotionCrafted?.Invoke(potionID, 1);
    }

    public void Brew()
    {
        if (isBrewing)
            return;

        string hint = GetBrewBlockHint() ?? "Чтобы сварить зелье, помешай в котле ложкой.";
        ShowStatus(hint);
    }

    private void ExecuteBrewResults()
    {
        RecipeMatcher();
        if (tempRecipes.Count > 0)
        {
            if (tempRecipes.Count == 1)
            {
                double deviation = 0;
                for (int i = 0; i < 9; i++)
                {
                    int diff = Mathf.Abs(attributesInCauldron[i] - tempRecipes[0].attributes[i]);
                    deviation += diff / tempRecipes[0].maxDeviation;
                }
                SpawnPotionResult(tempRecipes[0], deviation);
            }
            else
            {
                List<double> deviations = new List<double>();
                foreach (var item in tempRecipes)
                {
                    double deviation = 0;
                    for (int i = 0; i < 9; i++)
                    {
                        int diff = Mathf.Abs(attributesInCauldron[i] - item.attributes[i]);
                        deviation += diff / item.maxDeviation;
                    }
                    deviations.Add(deviation);
                }
                int index = deviations.IndexOf(deviations.Min());
                SpawnPotionResult(tempRecipes[index], deviations[index]);
            }
        }
        else
        {
            int index = attributesInCauldron.IndexOf(attributesInCauldron.Max());
            Instantiate(failedRecipes[index], resultPoint.transform);
            ShowStatus("Зелье не удалось.");
        }
        if (bucket_Behavior != null)
            bucket_Behavior.ResetWaterLLevels();

        tempRecipes = new List<Recipes>(recipes);
        attributesInCauldron = new List<int> { 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        ingridientsInCauldron.Clear();
        nextFloatingSlot = 0;
        isThereIngredient = false;
        ResetStirProgress();
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = waterSurface != null ? waterSurface.position : transform.position;
        float radius = stirRadius > 0f ? stirRadius : mouthRadius;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.7f);
        Gizmos.DrawWireSphere(center + Vector3.up * stirMinDepthOffset, radius);
        Gizmos.DrawWireSphere(center + Vector3.up * stirMaxHeightOffset, radius);
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.7f);
        Gizmos.DrawWireSphere(center, minStirOrbitRadius);
    }
}
