using UnityEngine;
using UnityEngine.Rendering;

namespace ELEC328.ProjectionMapping
{
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public sealed class UserViewProjection : MonoBehaviour
    {
        private static readonly int UserViewTexture = Shader.PropertyToID("_UserViewTexture");
        private static readonly int UserViewProjectionMatrix = Shader.PropertyToID("_UserViewProjection");

        [SerializeField] private Camera userCamera;
        [SerializeField] private Renderer[] projectionSurfaces;

        private Camera projectorCamera;
        private MaterialPropertyBlock properties;

        private void OnEnable()
        {
            projectorCamera = GetComponent<Camera>();
            properties = new MaterialPropertyBlock();
            RenderPipelineManager.beginCameraRendering += UpdateProjector;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= UpdateProjector;
        }

        private void UpdateProjector(ScriptableRenderContext context, Camera camera)
        {
            if (camera != projectorCamera || !userCamera || !userCamera.targetTexture ||
                projectionSurfaces == null)
                return;

            // Use Unity's logical projection to get bottom-left viewport UVs.
            Matrix4x4 viewProjection = userCamera.projectionMatrix * userCamera.worldToCameraMatrix;
            foreach (Renderer surface in projectionSurfaces)
            {
                if (!surface)
                    continue;

                surface.GetPropertyBlock(properties);
                properties.SetTexture(UserViewTexture, userCamera.targetTexture);
                properties.SetMatrix(UserViewProjectionMatrix, viewProjection);
                surface.SetPropertyBlock(properties);
            }
        }
    }
}
