using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using V = UnityEngine.Vector3;

namespace ProjectZ.MapEdit
{
    // The office scene owns its camera. Keep its full-screen background while
    // framing the room in the space left by the header, staff list and controls.
    public sealed partial class ZooOfficeRoom : IDisposable
    {
        const int RoomLayer = 30;
        internal Transform ConstructionRoot => root;
        readonly FurnitureArt furniture;
        readonly Transform root;
        readonly Camera camera;
        readonly RectTransform stage, canvas;
        Rect viewport;
        float aspect;
        readonly ZooOfficeStaff staff;
        public readonly int Expansion;
        // The lounge grows on each hire. Its last desk must never reuse the
        // first bedroom's bed, even when the office is already on screen.
        readonly GameObject[][] roomItems;
        readonly Mesh writingDesk;
        readonly Material paint;
        readonly Texture2D palette, falloff;
        readonly Mesh shell, footprint, roomShadow;
        readonly Material shadow;
        bool disposed, animate;

        static Transform Child(Transform parent, string name)
        {
            var obj = new GameObject(name) { layer = parent.gameObject.layer };
            obj.transform.SetParent(parent, false);
            return obj.transform;
        }

        static Transform Draw(Transform parent, string name, Mesh mesh, Material surface, bool cast = true)
        {
            var node = Child(parent, name);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            if (!cast) renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return node;
        }

        static ZooOfficeModels Models => Resources.Load<ZooOfficeModels>("StaffRoom/ZooOfficeModels");

        // Each model's original pivot is different. Anchor the centre of its
        // footprint to the floor and match the sitting/lying heights of the rigs.
        static void Model(Transform parent, Mesh mesh, Material material, V position, float yaw, V size)
        {
            var node = Draw(parent, mesh.name, mesh, material);
            var bounds = mesh.bounds;
            var dimensions = bounds.size;
            node.localScale = new V(size.x / dimensions.x, size.y / dimensions.y, size.z / dimensions.z);
            node.localRotation = Quaternion.Euler(0, yaw, 0);
            var foot = new V(bounds.center.x, bounds.min.y, bounds.center.z);
            node.localPosition = position - node.localRotation * V.Scale(foot, node.localScale);
        }

        // Also used by the shop's icon baker so every listing shows the item
        // that is actually supplied, including its computer and seating.
        public static GameObject CreateFurniture(StaffFurniture item, Transform parent, FurnitureArt art = null)
        {
            if (item is StaffFurniture.Workstation or StaffFurniture.MeetingTable
                or StaffFurniture.LoungeChair or StaffFurniture.LoungeChair2)
                return (art ?? throw new ArgumentNullException(nameof(art))).Create(item, parent);
            var models = Models;
            var group = Child(parent, item.ToString());
            switch (item)
            {
                case StaffFurniture.Bed:
                    Model(group, models.bed, models.atlas, V.zero, 90, new V(1.1f, .65f, 2.02f));
                    break;
                case StaffFurniture.Desk:
                    Model(group, models.workstation, models.atlas, new V(0, 0, .34f), 180, new V(1.62f, 1.27f, .80f));
                    Model(group, models.swivel, models.atlas, new V(.15f, 0, -.43f), 23, new V(.68f, 1.2f, .71f));
                    break;
                case StaffFurniture.Sofa:
                    Model(group, models.sofa, models.atlas, V.zero, 180, new V(2.1f, .96f, .95f));
                    break;
                case StaffFurniture.Plants:
                    Model(group, models.planter, models.atlas, V.zero, 0, new V(.54f, .53f, .54f));
                    Model(group, models.tree, models.atlas, new V(0, .36f, -.13f), 0, new V(.99f, 1.47f, 1.01f));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(item));
            }
            return group.gameObject;
        }

        public ZooOfficeRoom(Camera camera, RectTransform stage, int expansion = 0)
        {
            Expansion = expansion;
            roomItems = new GameObject[1 + ZooState.BedroomsAt(expansion)][];
            this.camera = camera;
            this.stage = stage;
            canvas = (RectTransform)stage.GetComponentInParent<Canvas>(true).rootCanvas.transform;
            root = new GameObject("Staff office interior") { layer = RoomLayer }.transform;
            if (root.gameObject.scene != camera.gameObject.scene)
                SceneManager.MoveGameObjectToScene(root.gameObject, camera.gameObject.scene);
            root.position = new V(0, 1200, 0);
            var builder = new ZooGuestArt.Builder(paletteWidth: 16);
            palette = builder.Palette;
            palette.name = "Office finishes";
            paint = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Office finishes" };
            paint.SetTexture("_BaseMap", palette);
            paint.SetFloat("_Smoothness", .04f);
            shell = BuildInterior(builder);
            BuildIncubators(builder);
            writingDesk = BuildDesk(builder);
            Draw(root, "Office", shell, paint, false);

            shadow = Resources.Load<Material>("ZooGuestShadow");
            (roomShadow, falloff) = GroundShadow();
            builder.Disc(V.zero, 1, 1, 0, 0xffffff, 24);
            footprint = builder.Bake("Office contact");
            furniture = new FurnitureArt();
            staff = new ZooOfficeStaff(root);

            camera.cullingMask = 1 << RoomLayer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(218, 242, 227, 255);
            camera.allowHDR = false;
            camera.useOcclusionCulling = false;
            camera.orthographic = true;
            camera.nearClipPlane = .25f;
            camera.farClipPlane = 80;
            camera.transform.rotation = Quaternion.Euler(39, -12, 0);
            Fit();
        }

        public void Fit()
        {
            if (disposed || !camera || !stage || !canvas) return;
            var rect = stage.rect;
            var screen = canvas.rect;
            if (rect.width <= 0 || rect.height <= 0 || screen.width <= 0 || screen.height <= 0) return;

            // Both the rendered room and its placement buttons use this same
            // rectangle in viewport units, including any safe-area insets.
            var local = canvas.worldToLocalMatrix * stage.localToWorldMatrix;
            var min = Rect.PointToNormalized(screen, local.MultiplyPoint3x4(rect.min));
            var max = Rect.PointToNormalized(screen, local.MultiplyPoint3x4(rect.max));
            var area = new Rect(min, max - min);
            float ratio = camera.aspect;
            if (area.width <= 0 || area.height <= 0 || ratio <= 0) return;
            if (viewport == area && Mathf.Approximately(aspect, ratio)) return;
            viewport = area;
            aspect = ratio;

            var view = camera.transform;
            var bounds = shell.bounds;
            var e = bounds.extents;
            float Extent(V axis) => Mathf.Abs(axis.x) * e.x + Mathf.Abs(axis.y) * e.y + Mathf.Abs(axis.z) * e.z;
            fullHeight = 1.04f * Mathf.Max(Extent(view.up) / area.height, Extent(view.right) / (area.width * ratio));
            ApplyFrame();
        }

        // A feathered footprint under the parquet edge, isolated from the
        // shared visitor material and the park's directional light.
        (Mesh, Texture2D) GroundShadow()
        {
            const int width = 192, height = 144;
            float half = (OfficeFloor.RightEdge(Expansion) + OfficeFloor.HalfWidth) * .5f;
            float x = half + .75f, z = OfficeFloor.OuterDepth + .75f;
            var mask = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                { name = "Office shadow", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            for (int row = 0; row < height; row++)
            for (int col = 0; col < width; col++)
            {
                float dx = Mathf.Max(0, Mathf.Abs((2 * col + 1f) / width - 1) * x - half);
                float dz = Mathf.Max(0, Mathf.Abs((2 * row + 1f) / height - 1) * z - OfficeFloor.OuterDepth);
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                byte opacity = (byte)Mathf.SmoothStep(225, 0, distance / .66f);
                pixels[row * width + col] = new Color32(255, 255, 255, opacity);
            }
            mask.SetPixels32(pixels);
            mask.Apply(false, true);
            var plane = new Mesh
            {
                name = "Office footprint",
                vertices = new[] { new V(-x,0,-z), new V(-x,0,z), new V(x,0,z), new V(x,0,-z) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            plane.UploadMeshData(true);
            var node = Draw(root, "Office shadow", plane, shadow, false);
            node.localPosition = new V(half - OfficeFloor.HalfWidth + .045f, -.38f, -.06f);
            var tint = new MaterialPropertyBlock();
            tint.SetTexture("_BaseMap", mask);
            tint.SetColor("_BaseColor", new Color(.08f, .23f, .18f, .24f));
            node.GetComponent<MeshRenderer>().SetPropertyBlock(tint);
            return (plane, mask);
        }

        void Contact(Transform parent, V origin, float rx, float rz)
        {
            var node = Draw(parent, "Contact", footprint, shadow, false);
            node.localPosition = origin + new V(-.035f, .021f, .035f);
            node.localScale = new V(rx, 1, rz);
        }

        void AddShadows(StaffFurniture item, Transform group, bool personal)
        {
            switch (item)
            {
                case StaffFurniture.Bed: Contact(group, V.zero, 1.13f, .69f); break;
                case StaffFurniture.Desk:
                    Contact(group, new V(0, 0, .34f), .94f, .51f);
                    if (!personal) Contact(group, new V(.15f, 0, -.43f), .40f, .38f);
                    break;
                case StaffFurniture.Sofa: Contact(group, V.zero, 1.14f, .59f); break;
                case StaffFurniture.Plants: Contact(group, V.zero, .36f, .31f); break;
                case StaffFurniture.Workstation:
                    Contact(group, new V(0, 0, .38f), 1.24f, .68f);
                    Contact(group, new V(0, 0, WorkChairZ), .43f, .42f);
                    break;
                case StaffFurniture.MeetingTable: Contact(group, V.zero, 1.14f, .64f); break;
                case StaffFurniture.LoungeChair:
                case StaffFurniture.LoungeChair2: Contact(group, V.zero, .44f, .39f); break;
            }
        }

        public void Refresh(ZooState data, long now, OfficePose[] layout, ZooKeeper focus = null,
            int room = 0, OfficePose[] personal = null)
        {
            if (disposed) return;
            RefreshIncubators(data, now);
            for (int n = 0; n <= data.Bedrooms; n++)
            {
                var poses = n == 0 ? layout : room == n && personal != null ? personal : data.Bedroom(n);
                if (roomItems[n] == null || roomItems[n].Length < poses.Length)
                    Array.Resize(ref roomItems[n], poses.Length);
                var items = roomItems[n];
                for (int i = 0; i < items.Length; i++)
                {
                    if (i >= poses.Length || !poses[i].placed)
                    {
                        if (items[i] && items[i].activeSelf) items[i].SetActive(false);
                        continue;
                    }
                    if (!items[i])
                    {
                        var item = ZooState.FurnitureAt(i);
                        items[i] = n > 0 && item == StaffFurniture.Desk ? WritingDesk() : CreateFurniture(item, root, furniture);
                        AddShadows(item, items[i].transform, n > 0);
                    }
                    items[i].transform.SetLocalPositionAndRotation(poses[i].Center, poses[i].Rotation);
                    if (!items[i].activeSelf) items[i].SetActive(true);
                }
            }
            animate = staff.Refresh(data, now, layout, focus, room, personal);
        }

        public void Tick(float deltaTime)
        {
            if (!disposed && animate) staff.Tick(deltaTime);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root) root.gameObject.SetActive(false);
            staff.Dispose();
            DisposeIncubators();
            furniture.Dispose();
            Object.Destroy(writingDesk);
            if (root) Object.Destroy(root.gameObject);
            Object.Destroy(roomShadow);
            Object.Destroy(falloff);
            Object.Destroy(footprint);
            Object.Destroy(shell);
            Object.Destroy(paint);
            Object.Destroy(palette);
        }

        // One draw call for the shell and the built-in hatching station.
        // The room dimensions match the floor used by the placement rules.
        Mesh BuildInterior(ZooGuestArt.Builder b)
        {
            const int Walnut = 0x8D593E, Oak = 0xC78753, Birch = 0xF2C688, Cream = 0xFFF1CC;
            const int Pine = 0x276D60, Sage = 0x73AD8D, Mint = 0x94C7A1, Wall = 0xF9EBC7;
            const int Glass = 0x99DAEA, Light = 0xDAF6EE, Brass = 0xF3AE46;
            const float w = OfficeFloor.HalfWidth, d = OfficeFloor.OuterDepth;
            float right = OfficeFloor.RightEdge(Expansion);
            float span = w + right, middle = (right - w) * .5f;
            const float west = -w - .09f, north = d + .09f;

            // Solid cut edges, with staggered parquet boards tucked into the rim.
            b.Box(new V(middle, -.22f, 0), span+.28f, .26f, 2*d+.28f, Walnut);
            b.Box(new V(middle, -.13f, 0), span+.32f, .064f, 2*d+.32f, Oak);
            b.Box(new V(middle, -.072f, 0), span+.36f, .095f, 2*d+.36f, Birch);
            b.Box(new V(middle, -.032f, 0), span+.05f, .027f, 2*d+.05f, Oak);
            int[] wood = { 0xEAC18A, 0xEDC992, 0xF4D19D, 0xEEC692, 0xF1C791 };
            const float step = 2*d / 33, plank = 3.2f;
            for (int row = 0; row < 33; row++)
            for (int col = 0; col <= Mathf.CeilToInt(span/plank); col++)
            {
                float from = -w - (row % 3) * plank / 3 + col * plank;
                float x0 = Mathf.Max(OfficeFloor.Hatchery.xMax, from), x1 = Mathf.Min(right, from + plank);
                if (x1 - x0 < .02f) continue;
                b.Box(new V((x0+x1)/2, -.01f, -d + (row+.5f)*step),
                    x1-x0-.011f, .02f, step-.012f, wood[(row*3+col*2+row/3) % wood.Length]);
            }
            b.Box(new V(right+.075f, -.01f, 0), .155f, .04f, 2*d+.28f, Birch);
            b.Box(new V(middle, -.01f, -d-.075f), span+.3f, .04f, .155f, Birch);

            // Both walls share a common rail height and solid posts at the open ends.
            void Rails(float y, float height, float depth, int color)
            {
                b.Box(new V(middle,y,north), span+.27f, height, depth, color);
                b.Box(new V(west,y,0), depth, height, 2*d+.27f, color);
            }
            Rails(1.33f, 2.66f, .18f, Wall);
            Rails(.42f, .84f, .205f, Sage);
            for (float x = -w+.5f; x < right; x += .5f)
                b.Box(new V(x, .46f, north-.112f), .043f, .76f, .031f, Mint);
            for (float z = -d+.5f; z < d; z += .5f)
                b.Box(new V(west+.112f, .46f, z), .031f, .76f, .043f, Mint);
            Rails(.065f, .13f, .28f, Pine);
            Rails(.84f, .078f, .28f, Pine);
            Rails(.91f, .068f, .33f, Birch);
            Rails(2.66f, .12f, .235f, Oak);
            Rails(2.75f, .09f, .30f, Birch);
            void Post(float x, float z)
            {
                b.Box(new V(x,1.33f,z), .245f, 2.66f, .245f, Oak);
                b.Box(new V(x,.166f,z), .272f, .37f, .272f, Walnut);
                b.Box(new V(x,2.63f,z), .28f, .13f, .28f, Birch);
            }
            Post(west,north);
            Post(west,-d);
            Post(right,north);

            // Recessed panes, deep sills and crossbars are part of the room,
            // independent of the decoration inventory.
            void Window(bool side, float center, float width)
            {
                void Piece(float dx, float y, float offset, float w, float h, float depth, int rgb)
                {
                    if (side) b.Box(new V(west+offset, y, center+dx), depth, h, w, rgb);
                    else b.Box(new V(center+dx, y, north-offset), w, h, depth, rgb);
                }
                Piece(0, 1.75f, .11f, width+.14f, 1.43f, .069f, Oak);
                Piece(0, 1.75f, .154f, width, 1.33f, .035f, Cream);
                Piece(0, 1.75f, .18f, width-.15f, 1.18f, .035f, Glass);
                Piece(0, 1.44f, .201f, width-.15f, .56f, .017f, 0xC5F0EA);
                Piece(0, 1.96f, .215f, width, .057f, .053f, Light);
                Piece(0, 1.75f, .221f, .062f, 1.3f, .054f, Cream);
                Piece(0, 1.1f, .219f, width+.31f, .104f, .32f, Birch);
                Piece(0, 1.03f, .155f, width+.17f, .052f, .124f, Walnut);
            }
            for (int i = 0; i < 4; i++) Window(false, -6 + 4*i, 3.08f);
            for (int i = 0; i <= Expansion; i++) Window(false, w + (i+.5f)*OfficeFloor.Bay, 3.86f);
            Window(true, 6.54f, 2.51f);
            Window(true, 3.49f, 2.93f);
            Window(true, -6.48f, 2.47f);
            Window(true, -.28f, 2.93f);

            // Entry door on the cutaway's left wall.
            const float door = -3.4f;
            b.Box(new V(west+.155f, 1.04f, door), .12f, 2.08f, 1.44f, Walnut);
            b.Box(new V(west+.22f, .99f, door), .058f, 1.98f, 1.24f, Pine);
            b.Box(new V(west+.256f, 1.43f, door), .045f, .82f, .94f, Mint);
            b.Box(new V(west+.279f, 1.43f, door), .03f, .70f, .80f, Glass);
            b.Box(new V(west+.26f, .49f, door), .03f, .68f, .94f, 0x327E64);
            b.Box(new V(west+.28f, .92f, door-.45f), .05f, .22f, .13f, Walnut);
            b.Orb(new V(west+.35f, .96f, door-.45f), .09f, .08f, .08f, Brass);
            BuildSuites(b);
            BuildHatchery(b);
            return b.Bake("Staff office walls, floor and hatchery");
        }
    }
}
