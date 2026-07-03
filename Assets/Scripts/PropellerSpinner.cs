using UnityEngine;

/// <summary>
/// Spins a propeller around the axis of its own (canted, mesh-baked) rotor disc.
///
/// The blades are airfoils whose shading normals point both up and down, so we
/// can't average normals to find the spin axis. Instead we run a tiny PCA over
/// the blade vertices: a rotor disc is wide in two directions and thin in the
/// third, so the smallest-variance eigenvector of the vertex cloud IS the disc
/// normal = the true spin axis. Computed once in Awake, in this transform's
/// local space, so it stays correct as the drone moves.
/// </summary>
[DisallowMultipleComponent]
public class PropellerSpinner : MonoBehaviour
{
    [Header("RPM source")]
    [Tooltip("Physics controller to read live, sign-correct RPM from. Auto-found in parents if left empty.")]
    public PropellersController controller;
    [Tooltip("Which of the 4 motors this prop is (LF=0, RF=1, RB=2, LB=3).")]
    public int motorIndex = 0;
    [Tooltip("Used when no controller is present (e.g. previewing in the editor).")]
    public float fallbackRPM = 3000f;

    [Header("Visual tuning")]
    [Tooltip("1 = faithful RPM (strobes/blurs at high rpm, like a real prop). Lower to keep blades readable.")]
    public float visualScale = 1f;
    [Tooltip("Cap on visible deg/sec so the blades don't dissolve into strobe. 0 = no cap (faithful).")]
    public float maxVisualDegPerSec = 0f;
    [Tooltip("Force a spin direction (+1 / -1). 0 = use the controller's CW sign.")]
    public float directionOverride = 0f;

    private Vector3 localAxis = Vector3.up;     // spin axis in local space
    private Vector3 localPivot = Vector3.zero;  // disc centre in local space

    void Awake()
    {
        if (controller == null)
            controller = GetComponentInParent<PropellersController>();
        ComputeAxisFromMesh();
    }

    void Update()
    {
        float rpm = controller != null ? controller.getRPM(motorIndex) : fallbackRPM;

        if (directionOverride != 0f)
            rpm = Mathf.Abs(rpm) * Mathf.Sign(directionOverride);

        float degPerSec = rpm / 60f * 360f * visualScale;
        if (maxVisualDegPerSec > 0f)
            degPerSec = Mathf.Clamp(degPerSec, -maxVisualDegPerSec, maxVisualDegPerSec);

        Vector3 worldAxis = transform.TransformDirection(localAxis);
        Vector3 worldPivot = transform.TransformPoint(localPivot);
        transform.RotateAround(worldPivot, worldAxis, degPerSec * Time.deltaTime);
    }

    /// <summary>
    /// PCA over the combined blade vertices (in this transform's local space):
    /// centroid = disc centre, smallest-eigenvector = disc normal = spin axis.
    /// </summary>
    void ComputeAxisFromMesh()
    {
        var filters = GetComponentsInChildren<MeshFilter>();

        // Pass 1: centroid.
        Vector3 sum = Vector3.zero;
        int n = 0;
        foreach (var f in filters)
        {
            var mesh = f.sharedMesh;
            if (mesh == null) continue;
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 local = transform.InverseTransformPoint(f.transform.TransformPoint(verts[i]));
                sum += local;
                n++;
            }
        }
        if (n < 3) return; // not enough geometry; keep the Vector3.up fallback
        Vector3 centroid = sum / n;

        // Pass 2: covariance (symmetric, so 6 unique terms).
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var f in filters)
        {
            var mesh = f.sharedMesh;
            if (mesh == null) continue;
            var verts = mesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 d = transform.InverseTransformPoint(f.transform.TransformPoint(verts[i])) - centroid;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
        }

        localPivot = centroid;
        localAxis = SmallestEigenvector(xx, xy, xz, yy, yz, zz).normalized;

        // Keep the axis pointing roughly "up" (along body +Y) for a consistent
        // sign; the controller's RPM sign then decides actual spin direction.
        if (Vector3.Dot(localAxis, Vector3.up) < 0f)
            localAxis = -localAxis;
    }

    /// <summary>
    /// Smallest eigenvector of a symmetric 3x3 matrix via Jacobi rotations.
    /// </summary>
    static Vector3 SmallestEigenvector(float a00, float a01, float a02,
                                       float a11, float a12, float a22)
    {
        // Working copy of the matrix.
        float[,] A = { { a00, a01, a02 }, { a01, a11, a12 }, { a02, a12, a22 } };
        // Accumulated eigenvectors (columns).
        float[,] V = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

        for (int sweep = 0; sweep < 32; sweep++)
        {
            // Largest off-diagonal magnitude.
            int p = 0, q = 1;
            float max = Mathf.Abs(A[0, 1]);
            if (Mathf.Abs(A[0, 2]) > max) { max = Mathf.Abs(A[0, 2]); p = 0; q = 2; }
            if (Mathf.Abs(A[1, 2]) > max) { max = Mathf.Abs(A[1, 2]); p = 1; q = 2; }
            if (max < 1e-12f) break;

            float app = A[p, p], aqq = A[q, q], apq = A[p, q];
            float phi = 0.5f * Mathf.Atan2(2f * apq, aqq - app);
            float c = Mathf.Cos(phi), s = Mathf.Sin(phi);

            // A = Jᵀ A J
            for (int k = 0; k < 3; k++)
            {
                float akp = A[k, p], akq = A[k, q];
                A[k, p] = c * akp - s * akq;
                A[k, q] = s * akp + c * akq;
            }
            for (int k = 0; k < 3; k++)
            {
                float apk = A[p, k], aqk = A[q, k];
                A[p, k] = c * apk - s * aqk;
                A[q, k] = s * apk + c * aqk;
            }
            // V = V J
            for (int k = 0; k < 3; k++)
            {
                float vkp = V[k, p], vkq = V[k, q];
                V[k, p] = c * vkp - s * vkq;
                V[k, q] = s * vkp + c * vkq;
            }
        }

        // Pick the column whose eigenvalue (diagonal) is smallest.
        int min = 0;
        if (A[1, 1] < A[min, min]) min = 1;
        if (A[2, 2] < A[min, min]) min = 2;
        return new Vector3(V[0, min], V[1, min], V[2, min]);
    }
}
