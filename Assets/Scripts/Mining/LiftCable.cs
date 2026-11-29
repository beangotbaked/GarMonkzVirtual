namespace GarMonkz.Mining
{
    using UnityEngine;

    /// <summary>
    /// The lift's single overhead steel cable + the wheeled carriage that rides it, joined to the cage car by a strut.
    /// The cable follows the car's route: centred just under the ceiling on level / sloped runs, and along the inner
    /// wall on vertical drops (so it never runs through the cage), meeting at each bend in one clean corner.
    /// The static cable + bend sheaves are built in the editor with <see cref="BuildCable"/>; at runtime this moves
    /// the carriage to the car's spot on the cable, keeps the strut connecting it to the cage roof / side, and spins the
    /// wheels with the distance travelled.
    /// </summary>
    [DefaultExecutionOrder(100)] // after ShaftElevator has moved the car
    public class LiftCable : MonoBehaviour
    {
        [SerializeField] private ShaftElevator elevator;
        [Tooltip("Rides the cable: +Z along the cable, -Y hangs toward the car.")]
        [SerializeField] private Transform carriage;
        [Tooltip("Unit cylinder (height 2 along Y) stretched from the carriage hanger to the car.")]
        [SerializeField] private Transform strut;
        [Tooltip("Mount plate where the strut meets the car.")]
        [SerializeField] private Transform strutFoot;
        [SerializeField] private Transform[] wheels;

        [Header("Geometry (must match the built cable)")]
        [SerializeField] private float ceilingOffset = 1.38f;
        [SerializeField] private float wallOffset = 1.0f;
        [SerializeField] private float wheelRadius = 0.045f;
        [SerializeField] private float hangerDrop = 0.11f;
        [SerializeField] private float strutThickness = 0.06f;
        [SerializeField] private Vector3 carHalfExtents = new Vector3(0.8f, 1.2f, 0.8f);

        private Vector3[] cable;
        private float[] cum;
        private float lastDistance;
        private float wheelAngle;
        private Quaternion carriageRot = Quaternion.identity;
        private bool placed;

        public Vector3 CarriagePosition => carriage != null ? carriage.position : transform.position;

        /// <summary>
        /// The cable as one polyline. Each route segment gets a straight offset run: centred just under the ceiling on
        /// level / sloped runs, and on ONE fixed wall side for a whole vertical drop (the side facing the level run it
        /// leads into, so it never runs through the cage). Neighbouring runs meet where their lines cross; when they don't
        /// (a drop whose wall side is square to the tunnel above), a short straight connector joins them.
        /// <paramref name="spanStart"/>[j] = index of the first cable point of route segment j's span; span j runs to
        /// spanStart[j + 1] (the last span runs to the end), so the carriage can follow the car by arc length.
        /// </summary>
        public static Vector3[] BuildCable(Vector3[] path, float ceiling, float wall, out int[] spanStart)
        {
            int n = path.Length, m = n - 1;
            var dirs = new Vector3[m]; var vert = new bool[m]; var offs = new Vector3[m];
            for (int j = 0; j < m; j++) { dirs[j] = (path[j + 1] - path[j]).normalized; vert[j] = Mathf.Abs(dirs[j].y) > 0.95f; }
            static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero; }
            for (int j = 0; j < m; j++)
            {
                if (!vert[j]) { offs[j] = Vector3.up * ceiling; continue; }
                // a drop (and any drops straight after it) keeps one wall side: toward the level run it leads into
                Vector3 side = Vector3.zero;
                for (int k = j + 1; k < m && side == Vector3.zero; k++) if (!vert[k]) side = Flat(dirs[k]);
                for (int k = j - 1; k >= 0 && side == Vector3.zero; k--) if (!vert[k]) side = Flat(dirs[k]);
                if (side == Vector3.zero) side = Vector3.right;
                offs[j] = side * wall;
            }

            var pts = new System.Collections.Generic.List<Vector3>();
            spanStart = new int[m];
            pts.Add(path[0] + offs[0]);
            spanStart[0] = 0;
            for (int i = 1; i < n - 1; i++)
            {
                int a = i - 1, b = i;
                var A0 = path[i] + offs[a]; var B0 = path[i] + offs[b];
                var da = dirs[a]; var db = dirs[b];
                Vector3 pa, pb;
                var cr = Vector3.Cross(da, db);
                if (cr.sqrMagnitude < 1e-6f) { pa = A0; pb = B0; } // straight on / station spur turnaround
                else
                {
                    // closest points of the two offset lines
                    var r = A0 - B0; float e = Vector3.Dot(da, db), f1 = Vector3.Dot(da, r), f2 = Vector3.Dot(db, r);
                    float den = 1f - e * e;
                    float sa = (e * f2 - f1) / den, sb = (f2 - e * f1) / den;
                    if (Mathf.Abs(sa) > 2.5f || Mathf.Abs(sb) > 2.5f) { pa = A0; pb = B0; }
                    else { pa = A0 + da * sa; pb = B0 + db * sb; }
                }
                spanStart[b] = pts.Count;            // this segment's span starts where the previous run ends
                pts.Add(pa);
                if ((pb - pa).sqrMagnitude > 1e-6f) pts.Add(pb); // short connector between non-crossing runs
            }
            pts.Add(path[n - 1] + offs[m - 1]);
            return pts.ToArray();
        }

        private int[] spanStart;
        private float[] cableCum;

        private void Awake()
        {
            if (elevator == null) elevator = GetComponentInParent<ShaftElevator>();
            if (elevator == null || elevator.PathPoints == null || elevator.PathPoints.Length < 2) { enabled = false; return; }
            var path = elevator.PathPoints;
            cable = BuildCable(path, ceilingOffset, wallOffset, out spanStart);
            cum = new float[path.Length];
            for (int i = 1; i < path.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            cableCum = new float[cable.Length];
            for (int i = 1; i < cable.Length; i++) cableCum[i] = cableCum[i - 1] + Vector3.Distance(cable[i - 1], cable[i]);
        }

        /// <summary>Point on the cable (and its direction) for a car at route distance <paramref name="d"/>.</summary>
        public void CableAt(float d, out Vector3 pos, out Vector3 dir)
        {
            d = Mathf.Clamp(d, 0f, cum[cum.Length - 1]);
            int j = 0;
            while (j < cum.Length - 2 && d > cum[j + 1]) j++;
            float f = Mathf.InverseLerp(cum[j], cum[j + 1], d);
            int s0 = spanStart[j], s1 = j + 1 < spanStart.Length ? spanStart[j + 1] : cable.Length - 1;
            float target = Mathf.Lerp(cableCum[s0], cableCum[s1], f);
            int k = s0;
            while (k < s1 - 1 && target > cableCum[k + 1]) k++;
            float g = Mathf.InverseLerp(cableCum[k], cableCum[k + 1], target);
            pos = Vector3.Lerp(cable[k], cable[k + 1], g);
            dir = (cable[k + 1] - cable[k]).normalized;
        }

        private void LateUpdate()
        {
            if (carriage == null || elevator.Car == null) return;
            float d = Mathf.Clamp(elevator.CarDistance, 0f, cum[cum.Length - 1]);
            CableAt(d, out var pos, out var dir);
            if (dir.sqrMagnitude < 0.5f) dir = carriage.forward;
            // (the carriage is the same front and back, so it keeps the cable's own direction instead of spinning
            //  round whenever the car changes direction)

            // no sideways roll: on level runs and ramps the carriage stays upright to the world (it only pitches with a
            // ramp); on vertical drops its top faces the wall the cable runs along, square to the shaft
            var car = elevator.Car.position;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, dir);
            if (up.sqrMagnitude < 0.01f)
            {
                up = Vector3.ProjectOnPlane(pos - car, Vector3.up);       // vertical drop: away from the car, toward the wall
                if (up.sqrMagnitude < 1e-4f) up = carriage.up;
            }
            var target = Quaternion.LookRotation(dir, up.normalized);
            // keep a consistent facing along the cable (never flip 180 degrees around)
            if (placed && Vector3.Dot(target * Vector3.forward, carriageRot * Vector3.forward) < -0.1f && Mathf.Abs(dir.y) < 0.95f)
                target = Quaternion.LookRotation(-dir, up.normalized);
            carriageRot = placed ? Quaternion.RotateTowards(carriageRot, target, 360f * Time.deltaTime) : target; // smooth turn at sheaves
            carriage.SetPositionAndRotation(pos, carriageRot);

            // wheels roll with the distance travelled
            float moved = Mathf.Abs(d - lastDistance);
            wheelAngle = Mathf.Repeat(wheelAngle + moved / Mathf.Max(0.005f, wheelRadius) * Mathf.Rad2Deg, 360f);
            if (wheels != null) foreach (var w in wheels) if (w != null) w.localRotation = Quaternion.Euler(wheelAngle, 0f, 0f) * Quaternion.Euler(0f, 0f, 90f);
            lastDistance = d;
            placed = true;

            // strut: from the carriage's hanger block straight to where that line meets the cage
            var hanger = carriage.TransformPoint(0f, -hangerDrop, 0f);
            var attach = CarSurfacePoint(car, hanger);
            var span = hanger - attach;
            float len = span.magnitude;
            if (strut != null)
            {
                strut.gameObject.SetActive(len > 0.005f);
                if (len > 0.005f)
                    strut.SetPositionAndRotation((hanger + attach) * 0.5f, Quaternion.FromToRotation(Vector3.up, span / len));
                strut.localScale = new Vector3(strutThickness, len * 0.5f + strutThickness * 0.5f, strutThickness);
            }
            if (strutFoot != null) strutFoot.SetPositionAndRotation(attach, Quaternion.FromToRotation(Vector3.up, len > 0.005f ? span / len : Vector3.up));
        }

        /// <summary>Where the ray from the car centre toward <paramref name="toward"/> leaves the (axis-aligned) cage.</summary>
        private Vector3 CarSurfacePoint(Vector3 center, Vector3 toward)
        {
            var v = toward - center;
            float t = float.MaxValue;
            for (int a = 0; a < 3; a++)
                if (Mathf.Abs(v[a]) > 1e-5f) t = Mathf.Min(t, carHalfExtents[a] / Mathf.Abs(v[a]));
            return center + v * Mathf.Min(1f, t);
        }
    }
}
