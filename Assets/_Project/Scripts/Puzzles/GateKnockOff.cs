using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Moves a gate's leaf when something beats on it from the far side: it jumps in its frame at each
/// blow (<see cref="Shudder"/>), leaning a little further out every time, and the last blow bursts it
/// into pieces of torn sheet that fly out (<see cref="KnockOff"/>). One job: the leaf's motion.
/// Dents in the metal are <see cref="MeshDent"/>'s; the blows, the dust and the sound are
/// <see cref="NemesisGateEntrance"/>'s.
///
/// WHY pieces (14/12/2026): the leaf used to fall whole, a physics fall baked once in the editor. It
/// landed too hard and went through whatever had no collider when it was baked. Small pieces with
/// live physics hit what is really there, and one that clips a prop is hardly seen.
///
/// The pieces are cut from the leaf's mesh as it is at that moment: dented, and subdivided by
/// <see cref="MeshDent"/> to ~0.2 m triangles. Its triangles are shared out among cells round
/// random points on the leaf's plane (more of them, so smaller pieces, round the blow), which gives
/// ragged, torn edges. The cut sides are left open: a sheet seen edge-on shows no rim. The first
/// cells are shards packed right round the blow and shot out hard in a cone (Iñaki 14/12: "que algunas
/// partes se vayan a la mierda desde el origen del golpe"). Each piece collides with its own convex
/// hull, and pieces that start inside one another ignore each other only until they come apart.
///
/// SETUP: <see cref="landingFloor"/> sits on the floor at the foot of the gate, on the side it falls
/// to, its blue arrow (forward) pointing that way.
/// </summary>
public class GateKnockOff : MonoBehaviour
{
    [Tooltip("La hoja que se mueve: el hijo \"Door\" del portón.")]
    [SerializeField] private Transform door;

    [Tooltip("Sobre el piso, al pie del portón, del lado hacia el que salen los pedazos, con la " +
             "flecha azul (forward) apuntando para ese lado.")]
    [SerializeField] private Transform landingFloor;

    [Tooltip("Colisionadores de la hoja: se apagan cuando revienta. Vacío = todos los que tenga la hoja.")]
    [SerializeField] private Collider[] doorColliders = Array.Empty<Collider>();

    [Tooltip("Pared invisible en la abertura: se prende cuando revienta la hoja. Detrás del portón " +
             "no hay piso. Los pedazos no chocan con ella.")]
    [SerializeField] private GameObject openingBlocker;

    [Header("Golpe (sacudón)")]
    [Tooltip("Segundos que tarda la hoja en asentarse después de un golpe.")]
    [SerializeField, Min(0.05f)] private float shudderSeconds = 0.35f;

    [Header("Pedazos")]
    [Tooltip("En cuántos pedazos se parte la hoja.")]
    [SerializeField, Range(2, 24)] private int pieceCount = 12;

    [Tooltip("La mitad de los cortes cae a esta distancia (m) del último golpe: ahí los pedazos " +
             "son más chicos.")]
    [SerializeField, Min(0.1f)] private float clusterRadius = 0.9f;

    [Tooltip("Semilla de los cortes: el mismo número da siempre los mismos pedazos.")]
    [SerializeField] private int seed = 1214;

    [Tooltip("Kilos por metro cuadrado de chapa (la masa de cada pedazo sale de su tamaño).")]
    [SerializeField, Min(0.1f)] private float density = 25f;

    [Tooltip("Metros que se achica la caja de colisión de cada pedazo por cada borde, en el plano de " +
             "la hoja. La hoja está metida 3 cm en las paredes y 9 cm en el techo: sin esto, los " +
             "pedazos del borde arrancan adentro de ellos.")]
    [SerializeField, Min(0f)] private float colliderInset = 0.1f;

    [Header("Lanzamiento")]
    [Tooltip("Velocidad (m/s) de un pedazo pegado al golpe.")]
    [SerializeField, Min(0f)] private float launchSpeed = 11f;

    [Tooltip("Velocidad (m/s) de un pedazo lejos del golpe.")]
    [SerializeField, Min(0f)] private float farSpeed = 6.5f;

    [Tooltip("Metros desde el golpe a los que un pedazo ya sale con la velocidad de lejos.")]
    [SerializeField, Min(0.1f)] private float falloffDistance = 2.5f;

    [Tooltip("Velocidad (m/s) hacia arriba que se suma a cada pedazo.")]
    [SerializeField] private float lift = 1.5f;

    [Tooltip("Metros detrás de la hoja, a la altura del golpe, desde donde sale el estallido: cada " +
             "pedazo vuela alejándose de ese punto. Más chico = se abren más hacia los costados.")]
    [SerializeField, Min(0.1f)] private float burstDepth = 1.2f;

    [Tooltip("Giro máximo (rad/s) de cada pedazo.")]
    [SerializeField, Min(0f)] private float spin = 10f;

    [Header("Esquirlas del golpe")]
    [Tooltip("Pedazos chicos cortados justo donde pega el último golpe, que salen disparados mucho " +
             "más fuerte que el resto. 0 = ninguno.")]
    [SerializeField, Range(0, 8)] private int blastCount = 3;

    [Tooltip("Metros alrededor del golpe donde se cortan las esquirlas: más chico, esquirlas más chicas.")]
    [SerializeField, Min(0.05f)] private float blastRadius = 0.4f;

    [Tooltip("Velocidad (m/s) de las esquirlas.")]
    [SerializeField, Min(0f)] private float blastSpeed = 16f;

    [Tooltip("Grados que se abren las esquirlas alrededor de la dirección hacia afuera.")]
    [SerializeField, Range(0f, 80f)] private float blastCone = 30f;

    [Tooltip("Giro máximo (rad/s) de las esquirlas.")]
    [SerializeField, Min(0f)] private float blastSpin = 25f;

    [Tooltip("Segundos tras los que un pedazo queda quieto y sin colisión aunque no se haya dormido.")]
    [SerializeField, Min(0.5f)] private float freezeAfterSeconds = 6f;

    // The pieces stay out of every probe (the Nemesis's sight, the player's interaction rays).
    private const string PieceLayerName = "Ignore Raycast";
    private const float MinPieceThickness = 0.02f;

    private Vector3 restPosition;
    private Quaternion restRotation;
    private bool restCaptured;
    private bool knockedOff;
    private CancellationTokenSource motionCts;
    private readonly List<Rigidbody> pieces = new List<Rigidbody>();

    // Every mesh the burst made (each piece's own and its collision hull: up to 2 per cell) and the
    // object holding the pieces. Runtime meshes are not owned by any scene object, so unloading the
    // scene would leave them in memory: destroyed with this component (see ReleaseBurst).
    private readonly List<Mesh> burstMeshes = new List<Mesh>();
    private GameObject burstHolder;

    // Pairs of pieces that start inside each other (cut from one sheet, their hulls overlap at the
    // ragged seams): they ignore each other only until they have come apart. See RestoreSeparated.
    private readonly List<(Collider a, Collider b)> apart = new List<(Collider, Collider)>();

    /// <summary>The leaf has burst: nothing moves it again.</summary>
    public bool IsKnockedOff => knockedOff;

    /// <summary>Unit direction, flat, the leaf is pushed and its pieces fly to.</summary>
    public Vector3 Outward
    {
        get
        {
            Vector3 forward = landingFloor != null ? landingFloor.forward : transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }
    }

    /// <summary>
    /// A blow from behind: the leaf jumps out by <paramref name="push"/> metres and rings back into
    /// its frame, leaning out <paramref name="leanDegrees"/> more than it did, for good.
    /// </summary>
    public void Shudder(float push, float leanDegrees)
    {
        if (door == null || knockedOff) return;
        CaptureRest();

        CancelMotion();
        restRotation = Quaternion.AngleAxis(leanDegrees, Vector3.Cross(Vector3.up, Outward)) * restRotation;

        motionCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        ShudderAsync(push, motionCts.Token).Forget();
    }

    /// <summary>
    /// Bursts the leaf, this frame, into pieces flying out from <paramref name="impactPoint"/> (the
    /// last blow, in the world: it is brought onto the leaf). The moment for the dust, the sound and
    /// the shake. Once only.
    /// </summary>
    public void KnockOff(Vector3 impactPoint)
    {
        if (door == null || knockedOff) return;
        CaptureRest();
        CancelMotion();

        knockedOff = true;
        foreach (Collider col in Colliders())
            if (col != null) col.enabled = false;
        if (openingBlocker != null) openingBlocker.SetActive(true);

        if (!Shatter(impactPoint)) LaunchWhole(impactPoint);

        IgnoreStartingContacts();
        motionCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        FreezeWhenSettledAsync(motionCts.Token).Forget();
    }

    // At load, while the leaf stands shut and undented.
    private void Awake() => CaptureRest();

    private void OnDestroy()
    {
        CancelMotion();
        ReleaseBurst();
    }

    /// <summary>
    /// Throws away what the burst made: the pieces' holder (it goes with the scene anyway; destroyed
    /// here too so a component removed on its own does not leave meshless pieces behind) and every
    /// runtime mesh, which nothing else frees.
    /// </summary>
    private void ReleaseBurst()
    {
        if (burstHolder != null) Destroy(burstHolder);
        burstHolder = null;

        foreach (Mesh mesh in burstMeshes)
            if (mesh != null) Destroy(mesh);
        burstMeshes.Clear();

        pieces.Clear();
        apart.Clear();
    }

    // ---------------------------------------------------------------- the cut

    /// <summary>One piece of the cut, worked out ahead of the burst (see <see cref="PrepareBurst"/>):
    /// which of the leaf mesh's vertices it takes and its triangles in its own numbering. Where those
    /// vertices are is only read at the burst, off the leaf as the dents left it.</summary>
    private sealed class PieceCut
    {
        public int[] vertices;
        public int[][] triangles;
        public Vector2[] uvs;
    }

    private PieceCut[] cut;
    private Mesh cutMesh;
    private int cutVertexCount;
    private Vector3 cutImpact;

    // How many directions round the leaf's plane a piece's hull is sampled in (see HullPoints).
    private const int HullDirections = 12;

    /// <summary>
    /// Works out the cut ahead of the burst: which cell every triangle of the leaf goes to. It is the
    /// costly half of the cut (measured 14/12 in the editor: ~9 ms, 23 the first time, for the ~35 000
    /// triangles of the subdivided leaf), so the burst's own frame only copies positions. Call it once
    /// the leaf's mesh is the one that will be dented (after <see cref="MeshDent.Prepare"/>): the cut
    /// goes by vertex index, so the dents that come later do not change it. Does nothing when it is
    /// already prepared for this mesh and point; the burst calls it too, for whoever did not.
    /// </summary>
    public void PrepareBurst(Vector3 impactPoint)
    {
        if (door == null) return;
        MeshFilter filter = door.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || !mesh.isReadable) return;

        if (cut != null && cutMesh == mesh && cutVertexCount == mesh.vertexCount &&
            (cutImpact - impactPoint).sqrMagnitude < 0.0001f)
            return;

        LeafPlane(mesh, out Vector3 centre, out Vector3 ua, out Vector3 ub, out Vector2 half);
        Vector2 OnPlane(Vector3 world) => new Vector2(Vector3.Dot(world - centre, ua), Vector3.Dot(world - centre, ub));

        Vector2 impact = OnPlane(impactPoint);
        impact = new Vector2(Mathf.Clamp(impact.x, -half.x, half.x), Mathf.Clamp(impact.y, -half.y, half.y));
        Vector2[] seeds = MakeSeeds(impact, half);

        // Where every vertex falls on the plane.
        Vector3[] vertices = mesh.vertices;
        Matrix4x4 toWorld = door.localToWorldMatrix;
        var flat = new Vector2[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) flat[i] = OnPlane(toWorld.MultiplyPoint3x4(vertices[i]));

        // Each triangle goes to the cell its middle is in: [piece][submesh] → original indices.
        int subMeshCount = mesh.subMeshCount;
        var cells = new List<int>[seeds.Length][];
        for (int p = 0; p < seeds.Length; p++)
        {
            cells[p] = new List<int>[subMeshCount];
            for (int s = 0; s < subMeshCount; s++) cells[p][s] = new List<int>();
        }

        for (int s = 0; s < subMeshCount; s++)
        {
            int[] tris = mesh.GetTriangles(s);
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector2 middle = (flat[tris[t]] + flat[tris[t + 1]] + flat[tris[t + 2]]) / 3f;
                List<int> cell = cells[Nearest(seeds, middle)][s];
                cell.Add(tris[t]);
                cell.Add(tris[t + 1]);
                cell.Add(tris[t + 2]);
            }
        }

        var uvs = new List<Vector2>();
        mesh.GetUVs(0, uvs);
        bool hasUv = uvs.Count == vertices.Length;

        // Each cell renumbered on its own.
        var remap = new int[vertices.Length];
        for (int i = 0; i < remap.Length; i++) remap[i] = -1;
        var used = new List<int>();
        var result = new PieceCut[seeds.Length];

        for (int p = 0; p < seeds.Length; p++)
        {
            used.Clear();
            var triangles = new int[subMeshCount][];
            for (int s = 0; s < subMeshCount; s++)
            {
                List<int> source = cells[p][s];
                triangles[s] = new int[source.Count];
                for (int i = 0; i < source.Count; i++)
                {
                    int original = source[i];
                    if (remap[original] < 0)
                    {
                        remap[original] = used.Count;
                        used.Add(original);
                    }
                    triangles[s][i] = remap[original];
                }
            }

            foreach (int original in used) remap[original] = -1;
            if (used.Count == 0) continue;

            var piece = new PieceCut { vertices = used.ToArray(), triangles = triangles };
            if (hasUv)
            {
                piece.uvs = new Vector2[used.Count];
                for (int i = 0; i < used.Count; i++) piece.uvs[i] = uvs[used[i]];
            }
            result[p] = piece;
        }

        cut = result;
        cutMesh = mesh;
        cutVertexCount = vertices.Length;
        cutImpact = impactPoint;
    }

    /// <summary>The leaf's plane in the world: its middle, the two long axes (the thinnest of the
    /// mesh's three is its normal) and half its size along each.</summary>
    private void LeafPlane(Mesh mesh, out Vector3 centre, out Vector3 ua, out Vector3 ub, out Vector2 half)
    {
        Bounds local = mesh.bounds;
        Vector3[] axes = { door.right, door.up, door.forward };
        float[] lengths =
        {
            door.TransformVector(Vector3.right * local.size.x).magnitude,
            door.TransformVector(Vector3.up * local.size.y).magnitude,
            door.TransformVector(Vector3.forward * local.size.z).magnitude,
        };
        int thin = lengths[0] <= lengths[1] && lengths[0] <= lengths[2] ? 0 : lengths[1] <= lengths[2] ? 1 : 2;
        int ia = (thin + 1) % 3, ib = (thin + 2) % 3;
        ua = axes[ia];
        ub = axes[ib];
        centre = door.TransformPoint(local.center);
        half = new Vector2(lengths[ia], lengths[ib]) * 0.5f;
    }

    /// <summary>
    /// Cuts the leaf's mesh into pieces and launches them; hides the leaf. False, with nothing done,
    /// when the mesh cannot be read.
    /// </summary>
    private bool Shatter(Vector3 impactPoint)
    {
        MeshFilter filter = door.GetComponent<MeshFilter>();
        MeshRenderer leafRenderer = door.GetComponent<MeshRenderer>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null || leafRenderer == null || !mesh.isReadable)
        {
            Debug.LogWarning($"[{nameof(GateKnockOff)}] '{name}': the leaf's mesh cannot be read " +
                             "(Read/Write Enabled off?): it flies out whole instead of bursting.", this);
            return false;
        }

        PrepareBurst(impactPoint);
        if (cut == null) return false;

        LeafPlane(mesh, out _, out Vector3 ua, out Vector3 ub, out _);
        Vector3[] vertices = mesh.vertices;
        Matrix4x4 toWorld = door.localToWorldMatrix;
        // The leaf's own normals (MeshDent keeps them up with the dents) and tangents: copied, not
        // worked out again for every piece (that was ~6 ms of the burst's frame, measured 14/12).
        Vector3[] normals = mesh.normals;
        if (normals.Length != vertices.Length) normals = null;
        Vector4[] tangents = mesh.tangents;
        if (tangents.Length != vertices.Length) tangents = null;

        GameObject holder = new GameObject($"{door.name} (pedazos)");
        if (gameObject.scene.IsValid()) SceneManager.MoveGameObjectToScene(holder, gameObject.scene);
        burstHolder = holder;

        for (int p = 0; p < cut.Length; p++)
        {
            if (cut[p] == null) continue;
            BuildPiece(p, cut[p], vertices, normals, tangents, toWorld, leafRenderer, holder.transform, impactPoint, ua, ub);
        }

        leafRenderer.enabled = false;
        return pieces.Count > 0;
    }

    /// <summary>
    /// Where the cuts go, on the leaf's plane (centred on the leaf, half-size <paramref name="half"/>):
    /// first the <see cref="blastCount"/> shards packed tight round the blow (seeds 0 to blastCount-1:
    /// <see cref="BuildPiece"/> launches those as shards), then half of the rest round the blow, the
    /// others anywhere. The same every time for the same seed.
    /// </summary>
    private Vector2[] MakeSeeds(Vector2 impact, Vector2 half)
    {
        var random = new System.Random(seed);
        float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

        int rest = Mathf.Max(2, pieceCount);
        var seeds = new Vector2[blastCount + rest];
        int clustered = blastCount + rest / 2;
        for (int i = 0; i < seeds.Length; i++)
        {
            Vector2 point;
            if (i < clustered)
            {
                float reach = i < blastCount ? blastRadius : clusterRadius;
                float angle = Range(0f, Mathf.PI * 2f);
                float radius = reach * Mathf.Sqrt(Range(0f, 1f));
                point = impact + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            else
            {
                point = new Vector2(Range(-half.x, half.x), Range(-half.y, half.y));
            }

            seeds[i] = new Vector2(Mathf.Clamp(point.x, -half.x, half.x), Mathf.Clamp(point.y, -half.y, half.y));
        }
        return seeds;
    }

    private static int Nearest(Vector2[] seeds, Vector2 point)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < seeds.Length; i++)
        {
            float distance = (seeds[i] - point).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// One piece: its vertices, where the dents left them, in a mesh of their own, in a frame turned
    /// like the leaf but not scaled (the leaf is a centimetre mesh scaled by ~100), centred on the
    /// piece. A hull round it to collide with, a rigidbody, and the launch.
    /// </summary>
    private void BuildPiece(int index, PieceCut piece, Vector3[] leafVertices, Vector3[] leafNormals,
                            Vector4[] leafTangents, Matrix4x4 toWorld,
                            MeshRenderer leafRenderer, Transform holder, Vector3 impactPoint,
                            Vector3 planeA, Vector3 planeB)
    {
        Quaternion turn = door.rotation;
        Quaternion unturn = Quaternion.Inverse(turn);

        int count = piece.vertices.Length;
        var positions = new Vector3[count];
        for (int i = 0; i < count; i++) positions[i] = unturn * toWorld.MultiplyPoint3x4(leafVertices[piece.vertices[i]]);

        // Centred on its own box, so the rigidbody turns about the piece's middle.
        var box = new Bounds(positions[0], Vector3.zero);
        for (int i = 1; i < count; i++) box.Encapsulate(positions[i]);
        for (int i = 0; i < count; i++) positions[i] -= box.center;

        var pieceMesh = new Mesh { name = $"{door.name} pedazo {index}" };
        burstMeshes.Add(pieceMesh);
        pieceMesh.indexFormat = count > 65535
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;
        pieceMesh.SetVertices(positions);
        if (piece.uvs != null) pieceMesh.SetUVs(0, piece.uvs);
        pieceMesh.subMeshCount = piece.triangles.Length;
        for (int s = 0; s < piece.triangles.Length; s++) pieceMesh.SetTriangles(piece.triangles[s], s);
        if (leafNormals != null)
        {
            // Normals go through the leaf's scale inverted (it is not uniform), then into the piece's
            // unscaled frame.
            Matrix4x4 normalToWorld = toWorld.inverse.transpose;
            var pieceNormals = new Vector3[count];
            for (int i = 0; i < count; i++)
                pieceNormals[i] = unturn * normalToWorld.MultiplyVector(leafNormals[piece.vertices[i]]).normalized;
            pieceMesh.SetNormals(pieceNormals);
        }
        else
        {
            pieceMesh.RecalculateNormals();
        }
        if (leafTangents != null)
        {
            // A tangent is a direction on the surface: it goes through the leaf's scale as it is.
            var pieceTangents = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                Vector4 t = leafTangents[piece.vertices[i]];
                Vector3 along = unturn * toWorld.MultiplyVector(t).normalized;
                pieceTangents[i] = new Vector4(along.x, along.y, along.z, t.w);
            }
            pieceMesh.SetTangents(pieceTangents);
        }
        pieceMesh.RecalculateBounds();

        var go = new GameObject(pieceMesh.name);
        go.layer = LayerMask.NameToLayer(PieceLayerName);
        go.transform.SetParent(holder, false);
        Vector3 pieceCentre = turn * box.center;
        go.transform.SetPositionAndRotation(pieceCentre, turn);

        // The collider before the MeshFilter: a MeshCollider added next to one takes its mesh and cooks
        // it, then once more as a convex hull when made convex (measured 14/12: ~2 ms a piece, 35 ms
        // of the burst's frame, all on a mesh thrown away a line later).
        MeshCollider collider = go.AddComponent<MeshCollider>();

        go.AddComponent<MeshFilter>().sharedMesh = pieceMesh;
        MeshRenderer pieceRenderer = go.AddComponent<MeshRenderer>();
        pieceRenderer.sharedMaterials = Trim(leafRenderer.sharedMaterials, piece.triangles.Length);
        pieceRenderer.shadowCastingMode = leafRenderer.shadowCastingMode;
        pieceRenderer.receiveShadows = leafRenderer.receiveShadows;

        // The piece's own shape to collide with (its convex hull), not a box: a box round a ragged
        // cell sticks out past it, and the pieces bumped off air or sank into one another. Shrunk on
        // the leaf's plane, so the edge pieces do not start inside the walls and ceiling the leaf is
        // set into.
        Vector3 inA = Abs(unturn * planeA), inB = Abs(unturn * planeB);
        float sizeA = Vector3.Dot(box.size, inA), sizeB = Vector3.Dot(box.size, inB);
        Vector3 shrink = Vector3.one
                         - inA * (1f - Shrunk(sizeA))
                         - inB * (1f - Shrunk(sizeB));

        List<Vector3> hullPoints = HullPoints(positions, inA, inB, shrink);
        var hullTriangles = new int[(hullPoints.Count - 2) * 3];
        for (int i = 1, o = 0; i < hullPoints.Count - 1; i++)
        {
            hullTriangles[o++] = 0;
            hullTriangles[o++] = i;
            hullTriangles[o++] = i + 1;
        }

        var hull = new Mesh { name = pieceMesh.name + " (colisión)" };
        burstMeshes.Add(hull);
        hull.SetVertices(hullPoints);
        hull.SetTriangles(hullTriangles, 0);

        collider.convex = true;
        collider.sharedMesh = hull;

        bool shard = index < blastCount;
        Rigidbody body = go.AddComponent<Rigidbody>();
        body.mass = Mathf.Max(shard ? 0.2f : 0.5f, sizeA * sizeB * density);
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.maxAngularVelocity = Mathf.Max(body.maxAngularVelocity, blastSpin, spin);
        Launch(body, pieceCentre, impactPoint, index, shard);

        pieces.Add(body);
    }

    /// <summary>
    /// The few points a piece's hull is made of, scaled by <paramref name="shrink"/>: its furthest
    /// vertex in each of <see cref="HullDirections"/> directions round the leaf's plane, level and
    /// tilted towards either face of the sheet (so the dents' bulge is in it), the furthest out of
    /// each face, and two points through the sheet so a piece that came out flat still has volume.
    /// Cooked off these few a hull costs next to nothing (~0.04 ms, measured 14/12), and it is the
    /// same hull as off every vertex of the piece (~1 000) to within the ragged edge's teeth.
    /// </summary>
    private static List<Vector3> HullPoints(Vector3[] positions, Vector3 inA, Vector3 inB, Vector3 shrink)
    {
        Vector3 across = Vector3.one - inA - inB;
        const int tilts = 3;
        int probes = HullDirections * tilts + 2;

        var directions = new Vector3[probes];
        for (int d = 0, o = 0; d < HullDirections; d++)
        {
            float angle = d * Mathf.PI * 2f / HullDirections;
            Vector3 round = inA * Mathf.Cos(angle) + inB * Mathf.Sin(angle);
            directions[o++] = round;
            directions[o++] = round + across * 0.6f;
            directions[o++] = round - across * 0.6f;
        }
        directions[probes - 2] = across;
        directions[probes - 1] = -across;

        var best = new int[probes];
        var furthest = new float[probes];
        for (int p = 0; p < probes; p++) furthest[p] = float.MinValue;

        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 v = positions[i];
            for (int p = 0; p < probes; p++)
            {
                Vector3 d = directions[p];
                float along = v.x * d.x + v.y * d.y + v.z * d.z;
                if (along > furthest[p])
                {
                    furthest[p] = along;
                    best[p] = i;
                }
            }
        }

        var points = new List<Vector3>(probes + 2);
        var taken = new HashSet<int>();
        foreach (int i in best)
            if (taken.Add(i)) points.Add(Vector3.Scale(positions[i], shrink));

        points.Add(across * (MinPieceThickness * 0.5f));
        points.Add(-across * (MinPieceThickness * 0.5f));
        return points;
    }

    /// <summary>How much a piece's collider is scaled along one side of the leaf so it loses
    /// <see cref="colliderInset"/> at each edge; never under a fifth of the piece.</summary>
    private float Shrunk(float size) =>
        size > 0.0001f ? Mathf.Max(0.2f, (size - colliderInset * 2f) / size) : 1f;

    /// <summary>The leaf could not be cut: it flies out whole, a box round its mesh.</summary>
    private void LaunchWhole(Vector3 impactPoint)
    {
        MeshFilter filter = door.GetComponent<MeshFilter>();
        BoxCollider collider = door.gameObject.AddComponent<BoxCollider>();
        if (filter != null && filter.sharedMesh != null)
        {
            collider.center = filter.sharedMesh.bounds.center;
            collider.size = filter.sharedMesh.bounds.size;
        }

        Rigidbody body = door.gameObject.AddComponent<Rigidbody>();
        body.mass = 60f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        Launch(body, collider.bounds.center, impactPoint, 0, false);
        pieces.Add(body);
    }

    // ---------------------------------------------------------------- the flight

    private void Launch(Rigidbody body, Vector3 pieceCentre, Vector3 impactPoint, int index, bool shard)
    {
        var random = new System.Random(seed * 31 + index);
        Vector3 velocity = shard ? ShardVelocity(random) : LaunchVelocity(pieceCentre, impactPoint, random);
        body.AddForce(velocity, ForceMode.VelocityChange);

        Vector3 turn = new Vector3((float)random.NextDouble() * 2f - 1f,
                                   (float)random.NextDouble() * 2f - 1f,
                                   (float)random.NextDouble() * 2f - 1f) * (shard ? blastSpin : spin);
        body.AddTorque(turn, ForceMode.VelocityChange);
    }

    /// <summary>
    /// A shard torn off right where the blow landed: shot out hard, anywhere inside a cone of
    /// <see cref="blastCone"/> degrees round the way out, so the burst reads as coming from the blow.
    /// </summary>
    private Vector3 ShardVelocity(System.Random random)
    {
        float tilt = blastCone * Mathf.Sqrt((float)random.NextDouble());
        float roll = (float)random.NextDouble() * 360f;
        Vector3 side = Vector3.Cross(Vector3.up, Outward).normalized;
        Vector3 direction = Quaternion.AngleAxis(roll, Outward) * (Quaternion.AngleAxis(tilt, side) * Outward);

        float speed = blastSpeed * (0.8f + 0.4f * (float)random.NextDouble());
        return direction * speed + Vector3.up * lift;
    }

    /// <summary>
    /// How a piece leaves the gate: away from a point <see cref="burstDepth"/> behind the leaf at the
    /// blow, so the whole sheet bursts open from where it was hit instead of only its middle flying
    /// and the rest dropping where it stood (measured 14/12 in an edit-mode run: straight out at
    /// 2.5–6 m/s, the big pieces fell 1–2 m from the gate, in a pile). Fastest next to the blow.
    /// Pieces below the blow would be aimed into the floor: most of that is taken off. A touch of
    /// noise so no two go the same way.
    /// </summary>
    private Vector3 LaunchVelocity(Vector3 pieceCentre, Vector3 impactPoint, System.Random random)
    {
        float closeness = 1f - Mathf.Clamp01(Vector3.Distance(pieceCentre, impactPoint) / falloffDistance);
        float speed = Mathf.Lerp(farSpeed, launchSpeed, closeness);

        Vector3 away = pieceCentre - (impactPoint - Outward * burstDepth);
        if (away.y < 0f) away.y *= 0.25f;
        Vector3 direction = away.sqrMagnitude > 0.0001f ? away.normalized : Outward;

        float jitter = 0.6f;
        Vector3 noise = new Vector3((float)random.NextDouble() - 0.5f,
                                    (float)random.NextDouble() - 0.5f,
                                    (float)random.NextDouble() - 0.5f) * (2f * jitter);

        return direction * speed + Vector3.up * lift + noise;
    }

    /// <summary>
    /// What a piece must not collide with as it appears, or physics throws it out of the overlap:
    /// the pieces it starts inside (only until they come apart, see <see cref="RestoreSeparated"/>:
    /// ignored for good, they flew through one another), the opening's invisible wall, and whatever
    /// else it already overlaps (the gate's frame).
    /// </summary>
    private void IgnoreStartingContacts()
    {
        var own = new List<Collider>(pieces.Count);
        foreach (Rigidbody body in pieces)
            if (body != null && body.TryGetComponent(out Collider col)) own.Add(col);

        for (int i = 0; i < own.Count; i++)
        {
            for (int j = i + 1; j < own.Count; j++)
            {
                if (!Overlapping(own[i], own[j])) continue;
                Physics.IgnoreCollision(own[i], own[j]);
                apart.Add((own[i], own[j]));
            }
        }

        if (openingBlocker != null)
            foreach (Collider wall in openingBlocker.GetComponentsInChildren<Collider>())
                foreach (Collider col in own)
                    Physics.IgnoreCollision(col, wall);

        foreach (Collider col in own)
        {
            Bounds bounds = col.bounds;
            foreach (Collider other in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity,
                                                          ~0, QueryTriggerInteraction.Ignore))
            {
                if (other == col || own.Contains(other) || other.isTrigger) continue;
                if (Overlapping(col, other)) Physics.IgnoreCollision(col, other);
            }
        }
    }

    /// <summary>Gives back the collisions between pieces that started inside each other, once they
    /// no longer are: from then on they knock into one another like any two loose pieces.</summary>
    private void RestoreSeparated()
    {
        for (int i = apart.Count - 1; i >= 0; i--)
        {
            (Collider a, Collider b) = apart[i];
            if (a == null || b == null || !a.enabled || !b.enabled)
            {
                apart.RemoveAt(i);
                continue;
            }

            if (Overlapping(a, b)) continue;
            Physics.IgnoreCollision(a, b, false);
            apart.RemoveAt(i);
        }
    }

    /// <summary>The two colliders are inside each other, as physics has them now (a rigidbody's own
    /// pose, not its interpolated transform).</summary>
    private static bool Overlapping(Collider a, Collider b)
    {
        Pose(a, out Vector3 positionA, out Quaternion rotationA);
        Pose(b, out Vector3 positionB, out Quaternion rotationB);
        return Physics.ComputePenetration(a, positionA, rotationA, b, positionB, rotationB, out _, out _);
    }

    private static void Pose(Collider col, out Vector3 position, out Quaternion rotation)
    {
        Rigidbody body = col.attachedRigidbody;
        if (body != null && body.transform == col.transform)
        {
            position = body.position;
            rotation = body.rotation;
            return;
        }

        position = col.transform.position;
        rotation = col.transform.rotation;
    }

    /// <summary>
    /// Each piece, once it is still (asleep) or after <see cref="freezeAfterSeconds"/>, stops being
    /// physics: kinematic and without its collider, so the scraps trip neither the player nor the
    /// Nemesis and cost nothing.
    /// </summary>
    private async UniTaskVoid FreezeWhenSettledAsync(CancellationToken token)
    {
        float elapsed = 0f;
        int left = pieces.Count;

        try
        {
            while (left > 0 || apart.Count > 0)
            {
                await UniTask.Yield(PlayerLoopTiming.FixedUpdate, token);
                elapsed += Time.fixedDeltaTime;
                RestoreSeparated();

                // A moment first: a piece is asleep for nothing before the launch has carried it.
                if (elapsed < 0.5f) continue;

                for (int i = 0; i < pieces.Count; i++)
                {
                    Rigidbody body = pieces[i];
                    if (body == null || body.isKinematic) continue;
                    if (!body.IsSleeping() && elapsed < freezeAfterSeconds) continue;

                    body.isKinematic = true;
                    if (body.TryGetComponent(out Collider col)) col.enabled = false;
                    left--;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Destroyed: the pieces go with the scene.
        }
    }

    // ---------------------------------------------------------------- the blows

    private async UniTaskVoid ShudderAsync(float push, CancellationToken token)
    {
        Vector3 outward = Outward;
        float elapsed = 0f;

        try
        {
            while (elapsed < shudderSeconds)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                elapsed += Time.deltaTime;

                // Out at once, back, a smaller bounce, still: a heavy sheet ringing in its frame.
                float s = Mathf.Clamp01(elapsed / shudderSeconds);
                float offset = push * Mathf.Sin(s * Mathf.PI * 2.5f) * (1f - s) * (1f - s);
                door.SetPositionAndRotation(restPosition + outward * offset, restRotation);
            }

            door.SetPositionAndRotation(restPosition, restRotation);
        }
        catch (OperationCanceledException)
        {
            // A new blow or the burst took over: it starts from wherever this left the leaf.
        }
    }

    private void CaptureRest()
    {
        if (restCaptured || door == null) return;
        restCaptured = true;
        restPosition = door.position;
        restRotation = door.rotation;
    }

    private Collider[] Colliders() =>
        doorColliders != null && doorColliders.Length > 0
            ? doorColliders
            : door != null ? door.GetComponentsInChildren<Collider>(true) : Array.Empty<Collider>();

    private static Material[] Trim(Material[] materials, int count)
    {
        if (materials.Length <= count) return materials;
        var trimmed = new Material[count];
        Array.Copy(materials, trimmed, count);
        return trimmed;
    }

    private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private void CancelMotion()
    {
        motionCts?.Cancel();
        motionCts?.Dispose();
        motionCts = null;
    }
}
