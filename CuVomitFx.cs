using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx.Logging;
using EFT.CameraControl;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// What comes out
    /// </summary>
    internal sealed class CuVomitFx
    {
        private const int MaxPuddles = 30;
        private const int MaxDrops = 160;
        private const int PuddleTexture = 256;
        private const int DropTexture = 64;
        private const int Looks = 2;

        private const float StreamSeconds = 1f;
        private const float DropsPerSecond = 130f;
        private const float DropLife = 1.5f;
        private const float StreamSpeed = 2.2f;
        private const float StreamPitch = 15f;
        private const float GroundRange = 2.5f;
        private const float PathStep = 0.04f;

        /// <summary>About as long as it falls from a standing player's mouth.</summary>
        private const float FlightSeconds = 0.4f;

        private const int Cells = 16;
        private const int Side = Cells + 1;
        private const float ProbeUp = 0.35f;
        private const float ProbeDown = 0.8f;
        private const float Lift = 0.01f;
        private const float GrowSeconds = 1.1f;
        private const float ClosedCutoff = 1.01f;
        private const float OpenCutoff = 0.5f;

        // Cut-out shaders with a pass for the game's deferred lighting
        private static readonly string[] ShaderNames = { "Legacy Shaders/Transparent/Cutout/Diffuse", "p0/Cutout/Bumped Diffuse" };

        private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private sealed class Puddle
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal Material Material;
            internal float GrowAt;
            internal bool Grown;
        }

        private struct Drop
        {
            internal bool Alive;
            internal Vector3 Position;
            internal Vector3 Speed;
            internal float Radius;
            internal float Age;
            internal int Cell;
        }

        /// <summary>One puddle. The same numbers give the same puddle on the same ground.</summary>
        internal struct PuddleShape
        {
            internal bool Blood;
            internal Vector3 Center;
            internal float Half;
            internal float Turn;
            internal int Look;
        }

        /// <param name="ahead">Level, length one.</param>
        /// <returns>False when there is no mouth right now.</returns>
        internal delegate bool MouthFinder(out Vector3 mouth, out Vector3 ahead);

        private readonly ManualLogSource _log;
        private readonly MouthFinder _finder;
        private readonly List<Puddle> _puddles = new List<Puddle>();
        private readonly Texture2D[] _puddleTextures = new Texture2D[Looks * 2];
        private readonly Texture2D[] _dropTextures = new Texture2D[2];
        private readonly Task<byte[]>[] _drawing = new Task<byte[]>[Looks * 2];
        private readonly Drop[] _drops = new Drop[MaxDrops];

        private Shader _shader;
        private bool _failed;
        private int _count;

        private GameObject _stream;
        private Mesh _streamMesh;
        private Material _streamMaterial;
        private Il2CppStructArray<Vector3> _vertices;
        private Il2CppStructArray<Vector3> _normals;
        private Il2CppStructArray<Vector2> _uvs;
        private Vector3 _origin;
        private float _emitLeft;
        private float _owed;
        private int _nextDrop;
        private bool _hasFloor;
        private Vector3 _floorPoint;
        private Vector3 _floorNormal;

        /// <param name="finder">The mouth of someone else. Null: your own, just below the view.</param>
        internal CuVomitFx(ManualLogSource log, MouthFinder finder = null)
        {
            _log = log;
            _finder = finder;
        }

        /// <summary>
        /// Call every frame during the build-up. The textures are drawn on another thread, which touches nothing of
        /// Unity's, and are handed over here one per frame, so nothing is left for the big moment.
        /// </summary>
        internal void Prepare(bool blood)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                if (_shader == null)
                {
                    _shader = FindShader();
                    return;
                }

                for (int look = 0; look < Looks; look++)
                {
                    if (_puddleTextures[Index(blood, look)] == null)
                    {
                        if (Drawing(blood, look).IsCompleted)
                        {
                            PuddleLook(blood, look);
                        }

                        return;
                    }
                }

                DropLook(blood);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>It comes out now.</summary>
        /// <param name="puddle">False when somebody else says where the puddle is.</param>
        /// <param name="told">Gets the puddle that was made.</param>
        internal void Begin(bool blood, bool puddle = true, Action<PuddleShape> told = null)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                Camera camera = RaidCamera();
                if (camera == null)
                {
                    return;
                }

                if (_shader == null)
                {
                    _shader = FindShader();
                }

                EndStream();
                if (!Mouth(camera, out Vector3 mouth, out Vector3 way))
                {
                    return;
                }

                _hasFloor = FindFloor(mouth, way * StreamSpeed, out _floorPoint, out _floorNormal, out float seconds);
                int layer = VisibleLayer(camera);
                BeginStream(blood, mouth, layer);
                if (_hasFloor && puddle)
                {
                    var shape = new PuddleShape
                    {
                        Blood = blood,
                        Center = _floorPoint,
                        Half = UnityEngine.Random.Range(0.6f, 1f) * 0.5f / CuVomitArt.MainRadius,
                        Turn = UnityEngine.Random.Range(0f, 360f),
                        Look = _count % Looks
                    };
                    AddPuddle(shape, Time.time + seconds, layer);
                    told?.Invoke(shape);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>A puddle that someone else made.</summary>
        internal void AddPuddle(PuddleShape shape)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                Camera camera = RaidCamera();
                if (_shader == null)
                {
                    _shader = FindShader();
                }

                AddPuddle(shape, Time.time + FlightSeconds, camera == null ? 0 : VisibleLayer(camera));
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Call from LateUpdate, every frame. Costs nothing while nothing moves.</summary>
        internal void LateTick()
        {
            if (_failed)
            {
                return;
            }

            try
            {
                foreach (Puddle puddle in _puddles)
                {
                    Grow(puddle);
                }

                if (!ReferenceEquals(_stream, null))
                {
                    TickStream(Time.deltaTime);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Nothing more comes out. What is already in the air still falls.</summary>
        internal void StopStream()
        {
            _emitLeft = 0f;
        }

        /// <summary>Raid over or mod off: removes and frees everything. Safe to call at any time.</summary>
        internal void Clear()
        {
            try
            {
                EndStream();
                foreach (Puddle puddle in _puddles)
                {
                    Remove(puddle);
                }

                _puddles.Clear();
                FreeAll(_puddleTextures);
                FreeAll(_dropTextures);
                Array.Clear(_drawing, 0, _drawing.Length);
            }
            catch (Exception exception)
            {
                _puddles.Clear();
                Report(exception);
            }

            _shader = null;
            _failed = false;
        }

        private void Fail(Exception exception)
        {
            // Off for the rest of the raid, and nothing half made stays behind.
            Report(exception);
            Clear();
            _failed = true;
        }

        private bool _reported;

        private void Report(Exception exception)
        {
            if (!_reported)
            {
                _reported = true;
                _log.LogError($"Casualties Unescaped: visible vomit is off for this raid: {exception}");
            }
        }

        private static Camera RaidCamera()
        {
            ICameraManager manager = CameraManager.Instance;
            return manager == null ? null : manager.Camera;
        }

        /// <summary>Your own is just below the view, so the stream comes into the picture from its lower edge.</summary>
        private bool Mouth(Camera camera, out Vector3 mouth, out Vector3 way)
        {
            Vector3 ahead;
            if (_finder != null)
            {
                if (!_finder(out mouth, out ahead))
                {
                    way = default;
                    return false;
                }
            }
            else
            {
                Transform view = camera.transform;
                mouth = view.position - view.up * 0.10f + view.forward * 0.06f;

                // Looking straight down the forward has no direction left, but then the top of the view has one.
                ahead = view.forward + view.up * Mathf.Max(0f, -view.forward.y);
                ahead.y = 0f;
                ahead = ahead.sqrMagnitude < 0.0001f ? Vector3.forward : ahead.normalized;
            }

            way = (ahead * Mathf.Cos(StreamPitch * Mathf.Deg2Rad) + Vector3.down * Mathf.Sin(StreamPitch * Mathf.Deg2Rad)).normalized;
            return true;
        }

        /// <summary>Follows the middle of the stream until it hits something. A wall sends it down to its foot.</summary>
        private static bool FindFloor(Vector3 from, Vector3 speed, out Vector3 point, out Vector3 normal, out float seconds)
        {
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            Vector3 position = from;
            seconds = 0f;
            for (float path = 0f; path < GroundRange;)
            {
                Vector3 next = position + speed * PathStep;
                speed += Physics.gravity * PathStep;
                seconds += PathStep;
                path += (next - position).magnitude;
                if (Physics.Linecast(position, next, out RaycastHit hit, mask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y < 0.5f && !Physics.Raycast(hit.point + hit.normal * 0.12f, Vector3.down, out hit, GroundRange, mask, QueryTriggerInteraction.Ignore))
                    {
                        break;
                    }

                    point = hit.point;
                    normal = hit.normal;

                    // Nothing that moves away later: a puddle would be left hanging in the air.
                    return hit.normal.y >= 0.5f && from.y - point.y <= GroundRange && hit.collider.attachedRigidbody == null;
                }

                position = next;
            }

            point = position;
            normal = Vector3.up;
            return false;
        }

        /// <summary>The Default layer, unless this camera does not draw it.</summary>
        private static int VisibleLayer(Camera camera)
        {
            int terrain = LayerMask.NameToLayer("Terrain");
            return (camera.cullingMask & 1) != 0 || terrain < 0 ? 0 : terrain;
        }

        private void AddPuddle(PuddleShape shape, float growAt, int layer)
        {
            var puddle = new Puddle
            {
                GrowAt = growAt
            };
            try
            {
                // Each one a little higher than the one before, so that two on the same spot do not flicker.
                float lift = Lift + _count % 6 * 0.0015f;
                puddle.Mesh = PuddleMesh(shape.Center, shape.Half, shape.Turn, lift);
                if (puddle.Mesh == null)
                {
                    return;
                }

                puddle.Material = CreateMaterial(PuddleLook(shape.Blood, shape.Look % Looks), ClosedCutoff);
                puddle.Object = CreateObject("CasualtiesUnescaped_Puddle", shape.Center, puddle.Mesh, puddle.Material, layer);
                _count++;
            }
            catch (Exception)
            {
                Remove(puddle);
                throw;
            }

            _puddles.Add(puddle);
            if (_puddles.Count > MaxPuddles)
            {
                Puddle oldest = _puddles[0];
                _puddles.RemoveAt(0);
                Remove(oldest);
            }
        }

        /// <summary>A flat grid laid over the ground. Null when there is hardly any ground to lie on.</summary>
        private static Mesh PuddleMesh(Vector3 center, float half, float turn, float lift)
        {
            int mask = LayersMaskController.HighPolyWithTerrainMask;
            Quaternion rotation = Quaternion.Euler(0f, turn, 0f);
            var vertices = new Vector3[Side * Side];
            var normals = new Vector3[Side * Side];
            var uvs = new Vector2[Side * Side];
            var solid = new bool[Side * Side];
            Vector3 above = center + Vector3.up * ProbeUp;
            for (int i = 0; i < vertices.Length; i++)
            {
                var uv = new Vector2(i % Side / (float)Cells, i / Side / (float)Cells);
                uvs[i] = uv;
                Vector3 flat = rotation * new Vector3((uv.x * 2f - 1f) * half, 0f, (uv.y * 2f - 1f) * half);
                normals[i] = Vector3.up;
                vertices[i] = flat;

                // The second test keeps it from coming out on the other side of a wall.
                if (!Physics.Raycast(above + flat, Vector3.down, out RaycastHit hit, ProbeDown, mask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.35f
                    || Physics.Linecast(above, above + flat, mask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                solid[i] = true;
                normals[i] = hit.normal;
                vertices[i] = hit.point - center + hit.normal * lift;
            }

            // Over the edge of a step it is cut instead of stretched.
            float steepest = 2f * half / Cells * 1.3f;
            var triangles = new List<int>(Cells * Cells * 6);
            for (int y = 0; y < Cells; y++)
            {
                for (int x = 0; x < Cells; x++)
                {
                    int a = y * Side + x;
                    int b = a + Side;
                    int c = b + 1;
                    int d = a + 1;
                    if (!solid[a] || !solid[b] || !solid[c] || !solid[d])
                    {
                        continue;
                    }

                    float low = Mathf.Min(Mathf.Min(vertices[a].y, vertices[b].y), Mathf.Min(vertices[c].y, vertices[d].y));
                    float high = Mathf.Max(Mathf.Max(vertices[a].y, vertices[b].y), Mathf.Max(vertices[c].y, vertices[d].y));
                    if (high - low > steepest)
                    {
                        continue;
                    }

                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                    triangles.Add(c);
                    triangles.Add(d);
                    triangles.Add(a);
                }
            }

            if (triangles.Count < 12)
            {
                return null;
            }

            Mesh mesh = CreateMesh("CasualtiesUnescaped_Puddle");
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Grow(Puddle puddle)
        {
            if (puddle.Grown || puddle.Material == null)
            {
                return;
            }

            float share = Mathf.Clamp01((Time.time - puddle.GrowAt) / GrowSeconds);
            puddle.Grown = share >= 1f;

            // Quick at first and then slower, the way a puddle spreads.
            puddle.Material.SetFloat(CutoffId, Mathf.Lerp(ClosedCutoff, OpenCutoff, Mathf.Sqrt(share)));
        }

        private static void Remove(Puddle puddle)
        {
            Free(puddle.Object);
            Free(puddle.Mesh);
            Free(puddle.Material);
        }

        private void BeginStream(bool blood, Vector3 mouth, int layer)
        {
            Array.Clear(_drops, 0, _drops.Length);
            _origin = mouth;
            _nextDrop = 0;
            _owed = 0f;
            _emitLeft = StreamSeconds;

            _vertices = new Il2CppStructArray<Vector3>(MaxDrops * 4);
            _normals = new Il2CppStructArray<Vector3>(MaxDrops * 4);
            _uvs = new Il2CppStructArray<Vector2>(MaxDrops * 4);
            var triangles = new int[MaxDrops * 6];
            for (int i = 0; i < MaxDrops; i++)
            {
                triangles[i * 6] = i * 4;
                triangles[i * 6 + 1] = i * 4 + 1;
                triangles[i * 6 + 2] = i * 4 + 2;
                triangles[i * 6 + 3] = i * 4 + 2;
                triangles[i * 6 + 4] = i * 4 + 3;
                triangles[i * 6 + 5] = i * 4;
            }

            _streamMesh = CreateMesh("CasualtiesUnescaped_Stream");
            _streamMesh.MarkDynamic();
            _streamMesh.vertices = _vertices;
            _streamMesh.normals = _normals;
            _streamMesh.uv = _uvs;
            _streamMesh.triangles = triangles;
            _streamMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
            _streamMaterial = CreateMaterial(DropLook(blood), OpenCutoff);
            _stream = CreateObject("CasualtiesUnescaped_Stream", mouth, _streamMesh, _streamMaterial, layer);
        }

        private void TickStream(float deltaTime)
        {
            Camera camera = RaidCamera();
            if (_stream == null || camera == null)
            {
                EndStream();
                return;
            }

            bool any = false;
            for (int i = 0; i < _drops.Length; i++)
            {
                if (_drops[i].Alive)
                {
                    Move(ref _drops[i], deltaTime);
                    any |= _drops[i].Alive;
                }
            }

            if (_emitLeft > 0f)
            {
                Emit(camera, deltaTime);
                any = true;
            }

            if (!any)
            {
                EndStream();
                return;
            }

            Transform view = camera.transform;
            Vector3 eye = view.position;
            for (int i = 0; i < _drops.Length; i++)
            {
                Draw(i, _drops[i], eye);
            }

            _streamMesh.vertices = _vertices;
            _streamMesh.normals = _normals;
            _streamMesh.uv = _uvs;
        }

        private void Emit(Camera camera, float deltaTime)
        {
            float done = 1f - _emitLeft / StreamSeconds;
            _emitLeft -= deltaTime;

            // Two heaves, the second one weaker.
            float push = done < 0.55f ? Mathf.Sin(done / 0.55f * Mathf.PI) : 0.6f * Mathf.Sin((done - 0.55f) / 0.45f * Mathf.PI);
            push = Mathf.Max(0.15f, push);
            _owed += DropsPerSecond * 1.6f * push * Mathf.Min(deltaTime, 0.1f);
            if (!Mouth(camera, out Vector3 mouth, out Vector3 way))
            {
                StopStream();
                return;
            }

            while (_owed >= 1f)
            {
                _owed -= 1f;
                ref Drop drop = ref _drops[_nextDrop];
                _nextDrop = (_nextDrop + 1) % MaxDrops;
                drop.Alive = true;
                drop.Age = 0f;
                drop.Cell = UnityEngine.Random.Range(0, 4);
                drop.Radius = UnityEngine.Random.Range(0.005f, 0.015f);
                drop.Speed = way * (StreamSpeed * UnityEngine.Random.Range(0.85f, 1.12f) * (0.8f + 0.2f * push)) + UnityEngine.Random.insideUnitSphere * 0.24f;

                // Spread over the way it made this frame, or a slow frame would show as a clump.
                drop.Position = mouth + UnityEngine.Random.insideUnitSphere * 0.012f;
                Move(ref drop, UnityEngine.Random.value * Mathf.Min(deltaTime, 0.1f));
            }
        }

        private void Move(ref Drop drop, float deltaTime)
        {
            drop.Age += deltaTime;
            drop.Speed += Physics.gravity * deltaTime;
            drop.Position += drop.Speed * deltaTime;
            if (drop.Age > DropLife || (_hasFloor && Vector3.Dot(drop.Position - _floorPoint, _floorNormal) <= 0f))
            {
                drop.Alive = false;
            }
        }

        /// <summary>A small card that faces the eye and is stretched along the way the drop flies.</summary>
        private void Draw(int index, in Drop drop, Vector3 eye)
        {
            int at = index * 4;
            if (!drop.Alive)
            {
                // Four corners on one point: nothing to draw.
                _vertices[at] = _vertices[at + 1] = _vertices[at + 2] = _vertices[at + 3] = Vector3.zero;
                return;
            }

            Vector3 away = (drop.Position - eye).normalized;
            Vector3 along = drop.Speed - away * Vector3.Dot(drop.Speed, away);
            float speed = along.magnitude;
            along = speed < 0.05f ? Vector3.Cross(away, Vector3.right).normalized : along / speed;
            Vector3 across = Vector3.Cross(along, away) * drop.Radius;
            along *= drop.Radius * (1f + Mathf.Min(speed * 0.45f, 2.2f));

            Vector3 middle = drop.Position - _origin;
            _vertices[at] = middle - across - along;
            _vertices[at + 1] = middle - across + along;
            _vertices[at + 2] = middle + across + along;
            _vertices[at + 3] = middle + across - along;

            Vector3 normal = (Vector3.up * 0.7f - away * 0.5f).normalized;
            _normals[at] = _normals[at + 1] = _normals[at + 2] = _normals[at + 3] = normal;

            float u = drop.Cell % 2 * 0.5f;
            float v = drop.Cell / 2 * 0.5f;
            _uvs[at] = new Vector2(u, v);
            _uvs[at + 1] = new Vector2(u, v + 0.5f);
            _uvs[at + 2] = new Vector2(u + 0.5f, v + 0.5f);
            _uvs[at + 3] = new Vector2(u + 0.5f, v);
        }

        private void EndStream()
        {
            _emitLeft = 0f;
            GameObject stream = _stream;
            Mesh mesh = _streamMesh;
            Material material = _streamMaterial;
            _stream = null;
            _streamMesh = null;
            _streamMaterial = null;
            _vertices = null;
            _normals = null;
            _uvs = null;
            Free(stream);
            Free(mesh);
            Free(material);
        }

        private static Shader FindShader()
        {
            foreach (string name in ShaderNames)
            {
                Shader shader = Shader.Find(name);
                if (shader != null && shader.isSupported)
                {
                    return shader;
                }
            }

            throw new InvalidOperationException("the game has no usable cut-out shader");
        }

        private Material CreateMaterial(Texture2D texture, float cutoff)
        {
            var material = new Material(_shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            if (!material.HasProperty(CutoffId) || !material.HasProperty(MainTexId))
            {
                // Without a cutoff this would be a solid square.
                Free(material);
                throw new InvalidOperationException($"the shader '{_shader.name}' has no cutoff");
            }

            material.SetTexture(MainTexId, texture);
            material.SetFloat(CutoffId, cutoff);
            return material;
        }

        private static Mesh CreateMesh(string name)
        {
            return new Mesh
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        private static GameObject CreateObject(string name, Vector3 position, Mesh mesh, Material material, int layer)
        {
            var holder = new GameObject(name)
            {
                layer = layer
            };
            holder.transform.position = position;
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.allowOcclusionWhenDynamic = false;
            return holder;
        }

        private static int Index(bool blood, int look)
        {
            return (blood ? Looks : 0) + look;
        }

        private Texture2D PuddleLook(bool blood, int look)
        {
            int index = Index(blood, look);
            if (_puddleTextures[index] == null)
            {
                // Waits only when it comes out before the drawing is done, which takes far less than the build-up.
                byte[] bytes = Drawing(blood, look).GetAwaiter().GetResult();
                _drawing[index] = null;
                _puddleTextures[index] = CreateTexture(PuddleTexture, bytes);
            }

            return _puddleTextures[index];
        }

        private Task<byte[]> Drawing(bool blood, int look)
        {
            int index = Index(blood, look);
            if (_drawing[index] == null)
            {
                // Together with others everyone draws the same ones.
                int seed = Coop.CuCoop.Active ? 4200 + index * 97 : UnityEngine.Random.Range(1, 100000);
                _drawing[index] = Task.Run(() => CuVomitArt.Puddle(PuddleTexture, seed, blood));
            }

            return _drawing[index];
        }

        private Texture2D DropLook(bool blood)
        {
            int index = blood ? 1 : 0;
            if (_dropTextures[index] == null)
            {
                _dropTextures[index] = CreateTexture(DropTexture, CuVomitArt.Drops(DropTexture, 11, blood));
            }

            return _dropTextures[index];
        }

        private static Texture2D CreateTexture(int size, byte[] bytes)
        {
            var colors = new Color32[size * size];
            for (int i = 0; i < colors.Length; i++)
            {
                // Not the constructor: that would be a call into the game for every pixel.
                colors[i].r = bytes[i * 4];
                colors[i].g = bytes[i * 4 + 1];
                colors[i].b = bytes[i * 4 + 2];
                colors[i].a = bytes[i * 4 + 3];
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "CasualtiesUnescaped_Vomit",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4
            };
            texture.SetPixels32(colors);
            texture.Apply(true, true);
            return texture;
        }

        private static void FreeAll(Texture2D[] textures)
        {
            for (int i = 0; i < textures.Length; i++)
            {
                Free(textures[i]);
                textures[i] = null;
            }
        }

        private static void Free(UnityEngine.Object thing)
        {
            if (thing != null)
            {
                UnityEngine.Object.Destroy(thing);
            }
        }
    }
}
