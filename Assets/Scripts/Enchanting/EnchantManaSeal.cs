using UnityEngine;

public class EnchantManaSeal : MonoBehaviour, IInteractable
{
    public void Interact(PlayerInteractor interactor)
    {
        GetComponentInParent<EnchantingStation>()?.SealRune();
    }
}
