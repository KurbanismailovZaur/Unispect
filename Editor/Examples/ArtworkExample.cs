using UnityEngine;

namespace Unispect.Examples
{
    [HideMonoScript]
    internal sealed class ArtworkExample : ScriptableObject
    {
        [PreviewMesh(190)] public Mesh mesh;
        [AssetDropdown("t:Material"), PreviewObject(76)] public Material material;
        [AssetDropdown("t:Texture2D", "Assets"), PreviewObject] public Texture2D texture;

        private void OnEnable()
        {
            if (!mesh) mesh = Resources.GetBuiltinResource<Mesh>("Capsule.fbx");
        }
    }
}
