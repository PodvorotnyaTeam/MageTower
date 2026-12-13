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

    [Header("Анимация перемешивания")]
    [Tooltip("Компонент Animator ложки (если не назначен в инспекторе, ищется автоматически на объекте Spoon)")]
    [SerializeField]
    private Animator spoonAnimator;
    [Tooltip("Имя анимации / состояния перемешивания")]
    [SerializeField]
    private string stirringAnimationName = "Stirring";

    public bool cauldronIsFull = false;
    public bool fireIsLit = false;
    bool isThereIngredient = false;
    private bool isBrewing = false;
    private bool IsHeated => campfire != null && campfire.state != null && campfire.state.isCampfireLit;

    private const float EntryDuration = 0.28f;
    private const float SinkDuration = 0.22f;
    private readonly List<FloatingIngredient> floatingIngredients = new();
    private int nextFloatingSlot;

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

        InitSpoonAnimator();
    }

    public void InitSpoonAnimator()
    {
        if (spoonAnimator != null) return;

        // 1. Поиск среди дочерних объектов общего родителя (котла)
        if (transform.parent != null)
        {
            Transform spoonTransform = transform.parent.Find("Spoon");
            if (spoonTransform != null)
            {
                spoonAnimator = spoonTransform.GetComponent<Animator>();
            }
        }

        // 2. Если не найден в родителе, ищем ложку со скриптом Animator по всей сцене (включая неактивные объекты)
        if (spoonAnimator == null)
        {
            GameObject[] rootObjects = gameObject.scene.GetRootGameObjects();
            foreach (var root in rootObjects)
            {
                var animators = root.GetComponentsInChildren<Animator>(true);
                foreach (var anim in animators)
                {
                    if (anim.gameObject.name.Equals("Spoon", StringComparison.OrdinalIgnoreCase))
                    {
                        spoonAnimator = anim;
                        break;
                    }
                }
                if (spoonAnimator != null) break;
            }
        }

        // 3. Если Spoon найден в сцене, но Animator на нем отсутствует, добавляем компонент автоматически
        if (spoonAnimator == null)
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

            if (spoonTransform != null)
            {
                spoonAnimator = spoonTransform.GetComponent<Animator>();
                if (spoonAnimator == null)
                {
                    spoonAnimator = spoonTransform.gameObject.AddComponent<Animator>();
                }
            }
        }
    }

    public void PlayStirringAnimation()
    {
        if (spoonAnimator == null)
        {
            InitSpoonAnimator();
        }

        if (spoonAnimator != null)
        {
            // Если объект Spoon выключен на сцене, активируем его
            if (!spoonAnimator.gameObject.activeSelf)
            {
                spoonAnimator.gameObject.SetActive(true);
            }

            // Убеждаемся, что Animator включен
            if (!spoonAnimator.enabled)
            {
                spoonAnimator.enabled = true;
            }

            // Если у ложки есть Rigidbody, делаем kinematic на время анимации, чтобы физика не сбивала движение
            Rigidbody rb = spoonAnimator.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
            }

            // Сбрасываем триггеры в контроллере, чтобы не было повторного перехода из Idle
            if (spoonAnimator.runtimeAnimatorController != null)
            {
                foreach (var param in spoonAnimator.parameters)
                {
                    if (param.type == AnimatorControllerParameterType.Trigger)
                    {
                        spoonAnimator.ResetTrigger(param.name);
                    }
                }
            }

            // Запускаем состояние анимации напрямую с начала ровно 1 раз
            spoonAnimator.Play(stirringAnimationName, 0, 0f);
        }
        else
        {
            Debug.LogWarning("[CauldronState] Не удалось найти Animator для объекта Spoon!");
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

        if (!cooking)
            return;

        for (int i = 0; i < ingridientsInCauldron.Count; i++)
        {
            var item = ingridientsInCauldron[i];
            if (item == null || CookIngredient(item.GetComponent<IngridientStats>()))
                ingridientsInCauldron.RemoveAt(i--);
        }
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

        string hint = !cauldronIsFull ? "Наполни котёл водой. Зажми ПКМ и поверни ведро над чашей." :
            !IsHeated ? "Разожги очаг. Положи три полена и поднеси петарду." :
            floatingIngredients.Count > 0 || ingridientsInCauldron.Count > 0 ? "Подожди, пока ингредиенты растворятся." :
            !isThereIngredient ? "Добавь ингредиенты в котёл." : null;
        if (hint != null)
        {
            FindFirstObjectByType<QuestTextUI>()?.ShowStatus(hint);
            return;
        }
        StartCoroutine(BrewRoutine());
    }

    private IEnumerator BrewRoutine()
    {
        isBrewing = true;
        PlayStirringAnimation();

        if (spoonAnimator != null)
        {
            // Ждем 1 кадр, чтобы Animator обновил состояние
            yield return null;

            float duration = 0f;
            if (spoonAnimator.runtimeAnimatorController != null)
            {
                foreach (var clip in spoonAnimator.runtimeAnimatorController.animationClips)
                {
                    if (clip.name == stirringAnimationName)
                    {
                        duration = clip.length;
                        break;
                    }
                }
            }

            if (duration > 0f)
            {
                float speed = Mathf.Max(0.0001f, spoonAnimator.speed);
                yield return new WaitForSeconds(duration / speed);
            }
            else
            {
                // Запасное ожидание по normalizedTime, если длительность клипа не найдена
                while (spoonAnimator != null &&
                       spoonAnimator.GetCurrentAnimatorStateInfo(0).IsName(stirringAnimationName) &&
                       spoonAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
                {
                    yield return null;
                }
            }
        }

        ExecuteBrewResults();
        isBrewing = false;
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
        }
        bucket_Behavior.ResetWaterLLevels();

        tempRecipes = new List<Recipes>(recipes);
        attributesInCauldron = new List<int> { 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        ingridientsInCauldron.Clear();
        nextFloatingSlot = 0;
        isThereIngredient = false;
    }
}
