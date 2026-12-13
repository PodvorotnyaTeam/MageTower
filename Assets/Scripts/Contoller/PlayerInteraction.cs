using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteractor : MonoBehaviour
{
    public float interactDistance = 3f;

    [Tooltip("Aim tolerance: a thin ray is hard to point at small items such as the firecracker.")]
    public float interactRadius = 0.1f;

    [Header("Held object physics")]
    [Tooltip("Top speed of a held object, so it cannot be driven into things hard enough to spin wildly.")]
    public float maxHoldSpeed = 6f;
    [Tooltip("Rotation damping while the object is held.")]
    public float heldAngularDamping = 10f;
    private float savedLinearDamping;
    private float savedAngularDamping;
    private float savedMaxAngularVelocity;
    public Transform holdPoint;

    [Header("Rotating a held object")]
    [Tooltip("Mouse sensitivity (degrees per pixel) while rotating a held object with right mouse button.")]
    public float rotateSensitivity = 0.3f;
    [Tooltip("Press this key while holding an object to smoothly reset its rotation back upright.")]
    public Key resetRotationKey = Key.R;
    [Tooltip("Degrees per second when resetting a held object back upright.")]
    public float resetRotationSpeed = 360f;
    [Tooltip("How quickly the held object follows the wanted rotation.")]
    public float heldRotationSpeed = 8f;
    [Tooltip("Top spin of a held object, radians per second.")]
    public float maxHeldAngularSpeed = 10f;
    [Tooltip("How far the object tips forward when forceTilt is enabled (degrees).")]
    public float maxTiltAngle = 110f;
    [Tooltip("Lets a script (or a test) tip the held object without mouse input.")]
    public bool forceTilt;
    private Quaternion heldRotationOffset = Quaternion.identity;
    private bool isResettingRotation;
    private CinemachineInputAxisController lookInput;

    [SerializeField]
    InputActionReference interactAction;
    [SerializeField]
    InputActionReference scrollAction;
    Camera cam;

    IGrabbable heldObject;
    Rigidbody heldRb;

    public float minHoldDistance = 0.5f;
    public float maxHoldDistance = 3.0f;
    public float holdAdjustSpeed = 2.0f;

    float currentHoldDistance = 1.5f;

    public IGrabbable HeldObject => heldObject;
    public static bool IsRotatingHeldObject { get; private set; }

    // Lets go of the held object and hands it over (used to put it in the pocket).
    public GameObject ReleaseHeld()
    {
        if (heldObject == null)
            return null;

        GameObject released = heldObject.gameObject;
        Drop();
        return released;
    }

    // The rays skip the "Ignore Raycast" (2) and "Water" (4) layers.
    int layerMask = ~((1 << 2) | (1 << 4));

    void Awake()
    {
        cam = Camera.main; // <-- КЛЮЧЕВО
        lookInput = FindFirstObjectByType<CinemachineInputAxisController>();
    }

    void OnDisable()
    {
        SetRotatingHeldObject(false);
    }

    void OnDestroy()
    {
        SetRotatingHeldObject(false);
    }

    public void OnInteract()
    {
        // a menu is open: E belongs to the UI, not to the world behind it
        if (PlayerInputHandler.fromInventory || EnchantingStation.IsTracing || WorkshopPanel.IsOpen)
            return;

        Debug.Log("[1] OnInteract вызван");

        if (!interactAction.action.triggered) { Debug.Log("[1a] action НЕ triggered"); return; }

        InteractNow();
    }

    // E was pressed: with an item in hand, hand it to the visitor you point at or drop it;
    // with empty hands, interact with whatever is pointed at.
    public void InteractNow()
    {
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        // Shop delivery boxes: a box in the hands is put down and opened, and pointing exactly
        // at a box opens it.
        var heldBox = heldObject != null ? heldObject.GetComponent<MageTower.Shop.DeliveryBox>() : null;

        if (heldBox != null)
        {
            Drop();
            heldBox.Interact(this);
            return;
        }

        if (heldObject == null && Physics.Raycast(ray, out RaycastHit boxHit, interactDistance, layerMask, QueryTriggerInteraction.Ignore))
        {
            var deliveryBox = boxHit.collider.GetComponentInParent<MageTower.Shop.DeliveryBox>();

            if (deliveryBox != null)
            {
                deliveryBox.Interact(this);
                return;
            }
        }

        if (heldRb != null && heldRb.TryGetComponent<IngridientStats>(out _) && TryDropIntoCauldron(ray))
            return;

        var interactable = FindTarget(ray);

        if (heldObject != null)
        {
            if (interactable is EnchantingStation station && station.PlaceHeld(this))
                return;

            // A visitor takes the item you hold (a quest hand-in) instead of it being dropped.
            if (interactable is NPCQuest)
            {
                Debug.Log("[1c] отдаём предмет из рук посетителю");
                interactable.Interact(this);
                return;
            }

            Debug.Log("[1b] держим объект -> Drop");
            Drop();
            return;
        }

        Debug.Log($"[3] IInteractable = {(interactable != null ? interactable.GetType().Name : "NULL")}");
        interactable?.Interact(this);
    }

    private bool TryDropIntoCauldron(Ray ray)
    {
        var hits = Physics.RaycastAll(ray, interactDistance, layerMask, QueryTriggerInteraction.Collide);
        float clearDistance = interactDistance;
        foreach (var hit in hits)
        {
            if (!hit.collider.isTrigger && !IsHeld(hit.collider))
                clearDistance = Mathf.Min(clearDistance, hit.distance);
        }

        foreach (var hit in hits)
        {
            if (hit.collider.isTrigger && hit.collider.TryGetComponent<CauldronState>(out var cauldron) &&
                cauldron.CanDepositFromAim(heldRb, ray, clearDistance))
            {
                var ingredient = heldRb;
                Drop();
                cauldron.DepositIngredient(ingredient);
                return true;
            }
        }
        return false;
    }

    // What the player is pointing at. Items win over other things near the crosshair (a sword
    // lying on the enchanting table, a firecracker on the floor), but nothing is picked through a wall.
    IInteractable FindTarget(Ray ray)
    {
        // 1. the exact ray: the nearest thing that is really there
        RaycastHit[] rayHits = Physics.RaycastAll(ray, interactDistance, layerMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(rayHits, (a, b) => a.distance.CompareTo(b.distance));

        IInteractable exact = null;
        float wall = interactDistance;

        foreach (var rayHit in rayHits)
        {
            // the item in your own hands is not what you are pointing at
            if (IsHeld(rayHit.collider))
                continue;

            exact = InteractableOf(rayHit.collider);
            wall = rayHit.distance;
            break;
        }

        if (exact is IGrabbable)
            return exact;

        // 2. a little aim assist: an item inside the aim radius, not behind the thing the ray hit
        IInteractable bestItem = null;
        IInteractable bestOther = null;
        float bestItemDistance = float.MaxValue;
        float bestOtherDistance = float.MaxValue;

        foreach (var sphereHit in Physics.SphereCastAll(ray, interactRadius, interactDistance, layerMask, QueryTriggerInteraction.Ignore))
        {
            if (IsHeld(sphereHit.collider) || sphereHit.distance > wall + 0.15f)
                continue;

            var target = InteractableOf(sphereHit.collider);

            if (target == null)
                continue;

            if (target is IGrabbable)
            {
                if (sphereHit.distance < bestItemDistance)
                {
                    bestItem = target;
                    bestItemDistance = sphereHit.distance;
                }
            }
            else if (sphereHit.distance < bestOtherDistance)
            {
                bestOther = target;
                bestOtherDistance = sphereHit.distance;
            }
        }

        if (bestItem != null)
            return bestItem;

        return exact != null ? exact : bestOther;
    }

    bool IsHeld(Collider collider)
    {
        return heldRb != null && collider.attachedRigidbody == heldRb;
    }

    // What a collider stands for. A grabbable with a kinematic body cannot be held (it is a display
    // sample lying in a spawner box), so pointing at it means pointing at the box it belongs to.
    static IInteractable InteractableOf(Collider collider)
    {
        var target = collider.GetComponent<IInteractable>();

        // an interactable object whose collider is on a child (a visitor, a shop piece)
        if (target == null)
            target = collider.GetComponentInParent<IInteractable>();

        if (target is IGrabbable grabbable
            && grabbable.TryGetComponent(out Rigidbody body)
            && body.isKinematic)
        {
            return grabbable.transform.parent != null
                ? grabbable.transform.parent.GetComponentInParent<IInteractable>()
                : null;
        }

        return target;
    }

    public void OnScroll()
    {
        if (heldObject == null) return;
        if (!scrollAction.action.triggered) return;
        float scrollInput = scrollAction.action.ReadValue<float>();
        currentHoldDistance += scrollInput * holdAdjustSpeed * Time.deltaTime;
        currentHoldDistance = Mathf.Clamp(currentHoldDistance, minHoldDistance, maxHoldDistance);

        UpdateHoldPoint();
    }
    public void Grab(IGrabbable obj)
    {
        Rigidbody body = obj.GetComponent<Rigidbody>();

        // a kinematic body cannot be moved by setting its velocity
        if (body == null || body.isKinematic)
        {
            Debug.LogWarning($"[Interactor] {obj.name} cannot be held: its Rigidbody is missing or kinematic.");
            return;
        }

        heldObject = obj;
        heldRb = body;

        heldRb.useGravity = false;
        savedLinearDamping = heldRb.linearDamping;
        savedAngularDamping = heldRb.angularDamping;
        savedMaxAngularVelocity = heldRb.maxAngularVelocity;
        heldRb.linearDamping = 10f;
        heldRb.angularDamping = heldAngularDamping;
        heldRb.maxAngularVelocity = maxHeldAngularSpeed;
        heldRotationOffset = Quaternion.identity;
        isResettingRotation = false;
        SetRotatingHeldObject(false);

        currentHoldDistance = Vector3.Distance(
        cam.transform.position,
        heldObject.transform.position
    );

        UpdateHoldPoint();
    }

    void UpdateHoldPoint()
    {
        holdPoint.localPosition = new Vector3(0f, 0f, currentHoldDistance);
    }

    bool IsUiBlockingRotation()
    {
        return Time.timeScale <= 0f
            || PlayerInputHandler.fromInventory
            || EnchantingStation.IsTracing
            || WorkshopPanel.IsOpen
            || MageTower.Shop.BookStation.IsAnyBookOpen;
    }

    void SetRotatingHeldObject(bool active)
    {
        IsRotatingHeldObject = active;
        if (active)
        {
            if (lookInput == null)
                lookInput = FindFirstObjectByType<CinemachineInputAxisController>();

            if (lookInput != null)
                lookInput.enabled = false;
        }
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame &&
            Time.timeScale > 0 && !PlayerInputHandler.fromInventory && !EnchantingStation.IsTracing &&
            !MageTower.Shop.BookStation.IsAnyBookOpen && cam != null)
        {
            if (FindTarget(cam.ViewportPointToRay(new Vector3(.5f, .5f, 0f))) is NPCQuest order)
                order.Defer();
        }
        if (heldRb == null)
        {
            SetRotatingHeldObject(false);
            return;
        }

        bool uiBlocked = IsUiBlockingRotation();
        if (!uiBlocked && Mouse.current != null)
        {
            // Adjust hold distance with mouse scroll
            float scrollInput = Mouse.current.scroll.ReadValue().y;
            currentHoldDistance += scrollInput * holdAdjustSpeed * Time.deltaTime;
            currentHoldDistance = Mathf.Clamp(currentHoldDistance, minHoldDistance, maxHoldDistance);
            // Update hold point position based on current hold distance
            holdPoint.localPosition = Vector3.forward * currentHoldDistance;
        }

        bool rotating = !uiBlocked && Mouse.current != null && Mouse.current.rightButton.isPressed;
        SetRotatingHeldObject(rotating);

        if (rotating)
        {
            isResettingRotation = false;
            Vector2 mouseDelta = Mouse.current.delta.ReadValue();
            if (mouseDelta.sqrMagnitude > 0f)
            {
                Quaternion yaw = Quaternion.AngleAxis(-mouseDelta.x * rotateSensitivity, Vector3.up);
                Quaternion pitch = Quaternion.AngleAxis(mouseDelta.y * rotateSensitivity, Vector3.right);
                heldRotationOffset = (yaw * pitch * heldRotationOffset).normalized;
            }
        }
        else if (!uiBlocked && Keyboard.current != null && Keyboard.current[resetRotationKey].wasPressedThisFrame)
        {
            isResettingRotation = true;
        }

        if (isResettingRotation)
        {
            heldRotationOffset = Quaternion.RotateTowards(heldRotationOffset, Quaternion.identity, resetRotationSpeed * Time.deltaTime);
            if (Quaternion.Angle(heldRotationOffset, Quaternion.identity) < 0.01f)
            {
                heldRotationOffset = Quaternion.identity;
                isResettingRotation = false;
            }
        }
    }
    void FixedUpdate()
    {
        if (heldRb == null) return;

        Vector3 dir = holdPoint.position - heldRb.position;
        heldRb.linearVelocity = Vector3.ClampMagnitude(dir * 20f, maxHoldSpeed);

        // Turn towards the wanted rotation: facing the way the player looks, plus the held rotation offset.
        // The object follows smoothly instead of spinning when it bumps into something.
        Vector3 forward = cam.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        Quaternion heading = Quaternion.LookRotation(forward.normalized, Vector3.up);
        Quaternion offset = forceTilt
            ? Quaternion.AngleAxis(maxTiltAngle, Vector3.right)
            : heldRotationOffset;
        Quaternion wanted = heading * offset;

        Quaternion delta = wanted * Quaternion.Inverse(heldRb.rotation);
        delta.ToAngleAxis(out float angle, out Vector3 axis);

        if (angle > 180f)
            angle -= 360f;

        if (float.IsNaN(axis.x) || float.IsInfinity(axis.x) || axis.sqrMagnitude < 0.0001f || Mathf.Abs(angle) < 0.01f)
            heldRb.angularVelocity = Vector3.zero;
        else
            heldRb.angularVelocity = Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * heldRotationSpeed), maxHeldAngularSpeed);
    }

    void Drop()
    {
        heldRb.useGravity = true;
        heldRb.linearDamping = savedLinearDamping;
        heldRb.angularDamping = savedAngularDamping;
        heldRb.maxAngularVelocity = savedMaxAngularVelocity;
        heldRotationOffset = Quaternion.identity;
        isResettingRotation = false;
        SetRotatingHeldObject(false);

        heldObject = null;
        heldRb = null;
    }
}
