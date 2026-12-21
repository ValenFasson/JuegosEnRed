using UnityEngine;

namespace Shooter.Flow
{
    public sealed class LiveOpsMapSelector : MonoBehaviour, IMatchMapSelector
    {
        [SerializeField] private MapRotationService rotation;

        // INTEGRATION: Remote Config must be ready before map selection.
        public string GetMap(int zeroBasedMatchIndex)
        {
            if (rotation == null)
            {
                return null;
            }

            return rotation.GetMap(zeroBasedMatchIndex);
        }
    }
}