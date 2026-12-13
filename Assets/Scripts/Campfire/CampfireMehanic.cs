using UnityEngine;

public class CampfireMehanic : MonoBehaviour
{
    private bool threePlanksInPlace;
    private GameObject plank1;
    private GameObject plank2;
    private GameObject plank3;
    private GameObject fire;
    private int k;
    public CampfireState state;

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
        if (other.gameObject.layer == 7 && !threePlanksInPlace)
        {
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
            switch (k)
            {
                case 1:
                    plank1.SetActive(true);
                    break;
                case 2:
                    plank2.SetActive(true);
                    break;
                case 3:
                    plank3.SetActive(true);
                    threePlanksInPlace = true;
                    break;
            }
            Destroy(plank);
        }
        TryLight(other);
    }

    private void OnTriggerStay(Collider other) => TryLight(other);

    private void TryLight(Collider other)
    {
        if (other.gameObject.layer == 8 && threePlanksInPlace && !state.isCampfireLit)
        {
            fire.SetActive(true);
            state.isCampfireLit = true;
            state.timeBeforeFireGone = 180;
        }
    }

    public void HardReset()
    {
        k = 0;
        plank1.SetActive(false);
        plank2.SetActive(false);
        plank3.SetActive(false);
        fire.SetActive(false);
        state.isCampfireLit = false;
        threePlanksInPlace = false;
    }
}
