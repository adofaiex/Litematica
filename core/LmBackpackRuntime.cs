using UnityEngine;

namespace Litematica
{
    /// <summary>
    /// MonoBehaviour stuck on the editor that owns the OnGUI pass for the charge
    /// indicator and the backpack overlay, and notifies the controller when it is
    /// destroyed (i.e. leaving the editor scene) so all state clears.
    /// </summary>
    internal sealed class LmBackpackRuntime : MonoBehaviour
    {
        private void OnGUI()
        {
            if (!Main.Settings.Enabled)
                return;

            BackpackController.DrawChargeOverlay();
            BackpackUi.DrawOverlay();
        }

        private void OnDestroy()
        {
            BackpackController.OnRuntimeDestroyed(this);
            BackpackUi.DestroyRuntimeAssets();
        }
    }
}