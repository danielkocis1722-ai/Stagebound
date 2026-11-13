using UnityEngine;
using UnityEngine.EventSystems;

// Uses the same EventSystem move/cancel actions as the existing menu buttons.
public class CarSelectNavigation : MonoBehaviour, ICancelHandler
{
    public CarSelectPanel panel;

    public void OnCancel(BaseEventData eventData)
    {
        if (panel != null)
            panel.Back();
        eventData.Use();
    }
}
