using UnityEngine;

public class ButtonBrew : MonoBehaviour, IInteractable
{
    public GameObject point;
    public void Interact(PlayerInteractor interactor)
    {
        CauldronState cauldron = point != null ? point.GetComponent<CauldronState>() : null;
        if (cauldron != null)
            cauldron.Brew();
        else
            FindFirstObjectByType<QuestTextUI>()?.ShowStatus("Помешай зелье ложкой в котле.");

        Debug.Log("Для варки нужно помешать зелье ложкой в котле");
    }
}
