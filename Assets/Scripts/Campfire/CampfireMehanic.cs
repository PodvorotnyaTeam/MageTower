using UnityEngine;

public class CampfireMehanic : MonoBehaviour
{
    private const int PlankLayer = 7;
    private const int FireLayer = 8;
    private const int MaxPlanks = 3;

    private bool threePlanksInPlace;
    private GameObject plank1;
    private GameObject plank2;
    private GameObject plank3;
    private GameObject fire;
    private int k;
    public CampfireState state;

    public int ActivePlankCount => k;

    public void Awake()
    {
        k = 0;
        threePlanksInPlace = false;
        plank1 = transform.GetChild(0).gameObject;
        plank2 = transform.GetChild(1).gameObject;
        plank3 = transform.GetChild(2).gameObject;
        fire = transform.GetChild(3).gameObject;
        state = GetComponent<CampfireState>();
    }

    public void OnTriggerEnter(Collider other)
    {
        TryAddPlank(other);
        TryLight(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryAddPlank(other);
        TryLight(other);
    }

    private void TryAddPlank(Collider other)
    {
        if (other.gameObject.layer != PlankLayer || k >= MaxPlanks || other.transform.IsChildOf(transform))
            return;

        Rigidbody body = other.attachedRigidbody;
        if (body != null && !body.detectCollisions)
            return;

        GameObject plank = body != null ? body.gameObject : other.gameObject;
        PlayerInteractor player = FindFirstObjectByType<PlayerInteractor>();
        if (player?.HeldObject?.gameObject == plank)
            player.ReleaseHeld();

        if (body != null)
            body.detectCollisions = false;
        else
            other.enabled = false;

        k++;
        UpdatePlankVisuals();

        if (state != null && state.isCampfireLit)
            state.AddPlankFuel();
        else if (k >= MaxPlanks)
            threePlanksInPlace = true;

        Destroy(plank);
    }

    public void BurnOnePlank()
    {
        if (k <= 1)
            return;

        k--;
        UpdatePlankVisuals();
    }

    private void UpdatePlankVisuals()
    {
        if (plank1 != null)
            plank1.SetActive(k >= 1);
        if (plank2 != null)
            plank2.SetActive(k >= 2);
        if (plank3 != null)
            plank3.SetActive(k >= 3);
    }

    private void TryLight(Collider other)
    {
        if (other.gameObject.layer == FireLayer && threePlanksInPlace && state != null && !state.isCampfireLit)
        {
            fire.SetActive(true);
            state.LightFire();
        }
    }

    public void HardReset()
    {
        k = 0;
        UpdatePlankVisuals();
        fire.SetActive(false);
        if (state != null)
        {
            state.isCampfireLit = false;
            state.ResetBurnProgress();
        }
        threePlanksInPlace = false;
    }
}
