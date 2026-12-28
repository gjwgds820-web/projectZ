using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ZooNeedMarker : MaskableGraphic, IPointerDownHandler
    {
        ZooAnimal owner, pressed;

        internal void Configure(ZooAnimal animal) => owner = animal;
        public void OnPointerDown(PointerEventData data) => pressed = owner;
        internal bool SameTarget => owner != null && owner == pressed;

        static void Oval(VertexHelper mesh, float x, float y, float w, float h, Color32 color)
        {
            const int steps = 20;
            int index = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x, y, 0), color, Vector2.zero);
            for (int i = 0; i < steps; i++)
            {
                float a = -2f * Mathf.PI * i / steps;
                mesh.AddVert(new Vector3(x + Mathf.Cos(a) * w, y + Mathf.Sin(a) * h, 0), color, Vector2.zero);
                mesh.AddTriangle(index, index + i + 1, index + (i + 1) % steps + 1);
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var ivory = new Color32(255, 249, 223, 255);
            var ruby = new Color32(191, 54, 45, 255);
            Oval(mesh, 0, -3, 21, 21, new Color32(28, 45, 33, 80));
            Oval(mesh, 0, 0, 21, 21, ruby);
            Oval(mesh, 0, 0, 18.5f, 18.5f, ivory);
            Oval(mesh, 0, 4, 3.7f, 9, ruby);
            Oval(mesh, 0, -9, 3.7f, 3.7f, ruby);
        }
    }
}
