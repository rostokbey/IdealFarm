using System;
using UnityEngine;

namespace IdealFarm
{
    // Placement is separate from ownership. A future server supplies account/farm IDs.
    [DisallowMultipleComponent]
    public sealed class FarmPlotModule : MonoBehaviour
    {
        public const int MaxVillageMembers = 4;
        public const int LayoutVersion = 1;
        [SerializeField] int previewSlot = -1;
        [SerializeField] Transform spawnAnchor;
        public int PreviewSlot => previewSlot;
        public Transform SpawnAnchor => spawnAnchor;
        public void ConfigurePreview(int slot, Transform spawn)
        {
            if (slot < -1 || slot >= MaxVillageMembers) throw new ArgumentOutOfRangeException(nameof(slot));
            previewSlot = slot;
            spawnAnchor = spawn;
        }
        public Vector3 ToFarmLocal(Vector3 worldPosition) => transform.InverseTransformPoint(worldPosition);
        public Vector3 ToWorld(Vector3 farmLocalPosition) => transform.TransformPoint(farmLocalPosition);
        public Quaternion ToFarmLocal(Quaternion worldRotation) => Quaternion.Inverse(transform.rotation) * worldRotation;
        public Quaternion ToWorld(Quaternion farmLocalRotation) => transform.rotation * farmLocalRotation;
    }
}