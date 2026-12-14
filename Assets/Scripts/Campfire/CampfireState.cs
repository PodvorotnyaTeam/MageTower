using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class CampfireState : MonoBehaviour
{
    public bool isCampfireLit;
    public float timeBeforeFireGone;
    [SerializeField]
    private CampfireMehanic campfire;

    [Header("Fire Timing")]
    [Tooltip("Стартовое время горения костра (в секундах). Через каждую 1/3 этого времени убирается одна доска.")]
    [Min(3f)]
    public float maxFireTime = 180f;

    [Tooltip("Сколько секунд добавляется к таймеру при подкидывании новой доски (таймер может расти выше maxFireTime).")]
    [Min(0f)]
    public float plankBonusTime = 80f;

    [Header("Audio")]
    [SerializeField]
    private AudioSource audioSource;
    [SerializeField]
    private AudioClip campfireSound;

    private float plankBurnElapsed;
    private float PlankBurnInterval => Mathf.Max(0.1f, maxFireTime / 3f);

    public void Awake()
    {
        isCampfireLit = false;
        timeBeforeFireGone = maxFireTime;
        plankBurnElapsed = 0f;

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (campfire == null)
        {
            campfire = GetComponent<CampfireMehanic>();
        }
    }

    public void LightFire()
    {
        isCampfireLit = true;
        timeBeforeFireGone = maxFireTime;
        plankBurnElapsed = 0f;
    }

    public void AddPlankFuel()
    {
        timeBeforeFireGone += plankBonusTime;
    }

    public void ResetBurnProgress()
    {
        plankBurnElapsed = 0f;
    }

    public void Update()
    {
        if (isCampfireLit)
        {
            timeBeforeFireGone -= Time.deltaTime;
            if (timeBeforeFireGone <= 0f)
            {
                timeBeforeFireGone = 0f;
                plankBurnElapsed = 0f;
                campfire.HardReset();
            }
            else if (campfire != null && campfire.ActivePlankCount > 1)
            {
                plankBurnElapsed += Time.deltaTime;
                float interval = PlankBurnInterval;
                if (plankBurnElapsed >= interval)
                {
                    plankBurnElapsed -= interval;
                    campfire.BurnOnePlank();
                }
            }
            else
            {
                plankBurnElapsed = 0f;
            }
        }

        if (isCampfireLit)
        {
            if (audioSource != null)
            {
                if (campfireSound != null && audioSource.clip != campfireSound)
                {
                    audioSource.clip = campfireSound;
                }

                if (audioSource.clip != null)
                {
                    audioSource.loop = true;
                    if (!audioSource.isPlaying)
                    {
                        audioSource.Play();
                    }
                }
            }
        }
        else
        {
            if (audioSource != null && audioSource.isPlaying)
            {
                audioSource.Stop();
            }
        }

    }

    private void OnDisable()
    {
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.Stop();
        }
    }
}
