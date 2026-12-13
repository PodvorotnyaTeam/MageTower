using System.Collections.Generic;
using UnityEngine;

public class Bucket_behavior : MonoBehaviour, IInteractable
{
    private const int IgnoreRaycastLayer = 2;
    private const float SurfaceOffset = 0.002f;

    [Header("Наклон")]
    public float tiltAngleThreshold = 45f; // угол, после которого ведро считается наклонённым
    public float rayDistance = 100f;

    [Header("Наполнение котла")]
    public float fillTime1 = 1f; // через сколько секунд налива включится 1 уровень воды
    public float fillTime2 = 2f;
    public float fillTime3 = 3f;

    private float pourTimer = 0f;
    private bool isFull;

    [SerializeField] private GameObject waterLevel1;
    [SerializeField] private GameObject waterLevel2;
    [SerializeField] private GameObject waterLevel3;
    [SerializeField] private CauldronState cauldronState;

    [Header("Струя воды")]
    [SerializeField, Min(0.005f)] private float streamRadius = 0.03f;
    [SerializeField] private Material waterMaterial;

    [Header("Лужа")]
    [Tooltip("Префаб / примитив лужи (если не задан, создаётся плоский цилиндр)")]
    [SerializeField] private GameObject puddlePrefab;
    [SerializeField, Min(0.01f)] private float puddleStartRadius = 0.15f;
    [SerializeField, Min(0.05f)] private float puddleMaxRadius = 0.6f;
    [SerializeField, Min(0.01f)] private float puddleGrowSpeed = 0.25f;
    [SerializeField, Min(0.001f)] private float puddleThickness = 0.01f;
    [SerializeField, Min(0.05f)] private float puddleMergeDistance = 0.35f;
    [Tooltip("Время в секундах, через которое лужа начинает высыхать после прекращения налива")]
    [SerializeField, Min(0.1f)] private float puddleLifetime = 10f;
    [Tooltip("Длительность плавного высыхания (уменьшения до нуля) в секундах")]
    [SerializeField, Min(0.1f)] private float puddleDryDuration = 2f;

    [Header("Звук воды")]
    [Tooltip("Источник звука воды (если не задан, ищется или создаётся на этом объекте)")]
    [SerializeField] private AudioSource waterAudioSource;
    [Tooltip("Звук льющейся воды (зацикливается, пока вода льётся)")]
    [SerializeField] private AudioClip waterPourSound;

    private IGrabbable grabbableComponent;
    private RaycastHit hit;

    private GameObject streamObject;
    private Material resolvedWaterMaterial;
    private readonly List<ActivePuddle> activePuddles = new List<ActivePuddle>();
    private int puddleLayerOrder;

    private class ActivePuddle
    {
        public GameObject Object;
        public Vector3 Position;
        public Vector3 Normal;
        public Vector3 BaseScale;
        public float CurrentRadius;
        public float PeakRadiusBeforeDry;
        public float DryTimer;
        public bool PouredThisFrame;
    }

    public void Awake()
    {
        isFull = false;
        grabbableComponent = GetComponent<IGrabbable>();
        if (waterAudioSource == null)
            waterAudioSource = GetComponent<AudioSource>();
        ResolveWaterMaterial();
    }

    private void OnDisable()
    {
        HideStream();
        UpdateWaterSound(false);
    }

    private void OnDestroy()
    {
        if (streamObject != null)
            Destroy(streamObject);
    }

    public void Update()
    {
        bool isTilted = IsTilted();

        Debug.DrawRay(transform.position, Vector3.down * rayDistance, isTilted ? Color.green : Color.red);

        // Наливаем/разливаем пока ведро наклонено и луч попадает в поверхность
        // Triggers are ignored: the cauldron's ingredient zone (a trigger) used to be the first thing the
        // ray hit, so the bucket only poured when it was lowered inside that zone.
        bool isPouring = false;
        if (isTilted && Physics.Raycast(transform.position, Vector3.down, out hit, rayDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            isPouring = true;
            UpdateStream(transform.position, hit.point);

            if (hit.collider.CompareTag("Cauldron's_bottom"))
            {
                if (!isFull)
                {
                    Debug.Log("Ray hitted");
                    pourTimer += Time.deltaTime;
                    UpdateWaterLevels();
                }
            }
            else
            {
                SpillPuddle(hit.point, hit.normal);
            }
        }
        else
        {
            HideStream();
        }

        UpdateWaterSound(isPouring);
        UpdateActivePuddles();
        // Если ведро выпрямили или луч ушёл мимо — просто ничего не делаем,
        // таймер и уже налитые уровни остаются как есть
    }

    private bool IsTilted()
    {
        //Debug.Log("is tilted");
        float currentAngle = Vector3.Angle(transform.up, Vector3.up);
        return currentAngle >= tiltAngleThreshold;
    }

    private void UpdateWaterLevels()
    {
        if (pourTimer >= fillTime1 && waterLevel1 != null && !waterLevel1.activeSelf)
            waterLevel1.SetActive(true);

        if (pourTimer >= fillTime2 && waterLevel2 != null && !waterLevel2.activeSelf)
            waterLevel2.SetActive(true);

        if (pourTimer >= fillTime3 && waterLevel3 != null && !waterLevel3.activeSelf)
        {
            waterLevel3.SetActive(true);
            isFull = true;

            if (cauldronState != null)
                cauldronState.cauldronIsFull = true;
        }
    }

    private void EnsureStreamObject()
    {
        if (streamObject != null)
            return;

        streamObject = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        streamObject.name = "WaterStream";
        PrepareNonBlockingVisual(streamObject);

        Material mat = ResolveWaterMaterial();
        if (mat != null && streamObject.TryGetComponent<Renderer>(out var rend))
            rend.sharedMaterial = mat;

        streamObject.SetActive(false);
    }

    private void UpdateStream(Vector3 start, Vector3 end)
    {
        EnsureStreamObject();

        Vector3 delta = end - start;
        float length = delta.magnitude;
        if (length < 0.001f)
        {
            HideStream();
            return;
        }

        if (!streamObject.activeSelf)
            streamObject.SetActive(true);

        streamObject.transform.position = (start + end) * 0.5f;
        streamObject.transform.rotation = Quaternion.FromToRotation(Vector3.up, delta / length);
        streamObject.transform.localScale = new Vector3(streamRadius * 2f, length * 0.5f, streamRadius * 2f);
    }

    private void HideStream()
    {
        if (streamObject != null && streamObject.activeSelf)
            streamObject.SetActive(false);
    }

    private void SpillPuddle(Vector3 hitPoint, Vector3 hitNormal)
    {
        Vector3 normal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;

        ActivePuddle closest = null;
        float closestSqrDist = float.MaxValue;

        for (int i = 0; i < activePuddles.Count; i++)
        {
            ActivePuddle p = activePuddles[i];
            if (p.Object == null)
                continue;

            if (Vector3.Dot(p.Normal, normal) <= 0.8f)
                continue;

            float mergeDist = Mathf.Max(puddleMergeDistance, p.CurrentRadius * 0.85f);
            float sqrDist = (p.Position - hitPoint).sqrMagnitude;
            if (sqrDist <= mergeDist * mergeDist && sqrDist < closestSqrDist)
            {
                closest = p;
                closestSqrDist = sqrDist;
            }
        }

        if (closest != null)
        {
            closest.PouredThisFrame = true;
            closest.DryTimer = 0f;
            float maxRadius = Mathf.Max(puddleStartRadius, puddleMaxRadius);
            closest.CurrentRadius = Mathf.Min(maxRadius, closest.CurrentRadius + puddleGrowSpeed * Time.deltaTime);
            closest.PeakRadiusBeforeDry = closest.CurrentRadius;
            ApplyPuddleScale(closest);
            return;
        }

        GameObject obj;
        Vector3 baseScale;
        float offsetDist;

        if (puddlePrefab != null)
        {
            obj = Instantiate(puddlePrefab);
            baseScale = obj.transform.localScale;
            offsetDist = SurfaceOffset;
        }
        else
        {
            obj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            obj.name = "WaterPuddle";
            baseScale = new Vector3(puddleStartRadius * 2f, puddleThickness * 0.5f, puddleStartRadius * 2f);
            offsetDist = puddleThickness * 0.5f + SurfaceOffset;

            Material mat = ResolveWaterMaterial();
            if (mat != null && obj.TryGetComponent<Renderer>(out var rend))
                rend.sharedMaterial = mat;
        }

        PrepareNonBlockingVisual(obj);
        obj.transform.position = hitPoint + normal * (offsetDist + (puddleLayerOrder++ % 10) * 0.0003f);
        obj.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
        obj.transform.localScale = baseScale;

        activePuddles.Add(new ActivePuddle
        {
            Object = obj,
            Position = hitPoint,
            Normal = normal,
            BaseScale = baseScale,
            CurrentRadius = puddleStartRadius,
            PeakRadiusBeforeDry = puddleStartRadius,
            DryTimer = 0f,
            PouredThisFrame = true
        });
    }

    private void UpdateActivePuddles()
    {
        for (int i = activePuddles.Count - 1; i >= 0; i--)
        {
            ActivePuddle p = activePuddles[i];
            if (p.Object == null)
            {
                activePuddles.RemoveAt(i);
                continue;
            }

            if (p.PouredThisFrame)
            {
                p.PouredThisFrame = false;
                continue;
            }

            p.DryTimer += Time.deltaTime;
            if (p.DryTimer >= puddleLifetime)
            {
                float dryProgress = (p.DryTimer - puddleLifetime) / Mathf.Max(0.001f, puddleDryDuration);
                if (dryProgress >= 1f)
                {
                    Destroy(p.Object);
                    activePuddles.RemoveAt(i);
                    continue;
                }

                p.CurrentRadius = Mathf.Lerp(p.PeakRadiusBeforeDry, 0f, dryProgress);
                ApplyPuddleScale(p);
            }
        }
    }

    private void ApplyPuddleScale(ActivePuddle puddle)
    {
        float factor = puddle.CurrentRadius / Mathf.Max(0.001f, puddleStartRadius);
        puddle.Object.transform.localScale = new Vector3(
            puddle.BaseScale.x * factor,
            puddle.BaseScale.y,
            puddle.BaseScale.z * factor);
    }

    private static void PrepareNonBlockingVisual(GameObject obj)
    {
        foreach (Collider col in obj.GetComponentsInChildren<Collider>(true))
            Destroy(col);

        SetLayerRecursively(obj.transform, IgnoreRaycastLayer);
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
            SetLayerRecursively(root.GetChild(i), layer);
    }

    private Material ResolveWaterMaterial()
    {
        if (waterMaterial != null)
            return waterMaterial;

        if (resolvedWaterMaterial == null && waterLevel1 != null && waterLevel1.TryGetComponent<Renderer>(out var rend))
            resolvedWaterMaterial = rend.sharedMaterial;

        return resolvedWaterMaterial;
    }

    private void UpdateWaterSound(bool isPouring)
    {
        if (isPouring && waterPourSound != null)
        {
            if (waterAudioSource == null)
                waterAudioSource = GetComponent<AudioSource>();

            if (waterAudioSource == null)
            {
                waterAudioSource = gameObject.AddComponent<AudioSource>();
                waterAudioSource.playOnAwake = false;
                waterAudioSource.spatialBlend = 1f;
            }

            if (waterAudioSource.clip != waterPourSound)
                waterAudioSource.clip = waterPourSound;

            waterAudioSource.loop = true;
            if (!waterAudioSource.isPlaying)
                waterAudioSource.Play();
        }
        else if (!isPouring && waterAudioSource != null && waterAudioSource.isPlaying && waterAudioSource.clip == waterPourSound)
        {
            waterAudioSource.Stop();
        }
    }

    public void Interact(PlayerInteractor interactor)
    {
        interactor.Grab(grabbableComponent);
    }

    public void ResetWaterLLevels()
    {
        waterLevel1.SetActive(false);
        waterLevel2.SetActive(false);
        waterLevel3.SetActive(false);
        cauldronState.cauldronIsFull = false;
        isFull = false;
        pourTimer = 0f;
    }
}
