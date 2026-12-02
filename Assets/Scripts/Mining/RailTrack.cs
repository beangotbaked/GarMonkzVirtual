namespace GarMonkz.Mining
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Ordered polyline of control points that defines one of the two parallel minecart rails along the dirt path.
    ///
    /// Downbound: Start/Hub -> Zone 1 -> Zone 2 -> ... -> Zone 6
    /// Upbound:   Zone 6   -> Zone 5 -> ...   -> Zone 1 -> Start/Hub
    ///
    /// Each control point names the cave zone (0 for the Hub / Start) that's standing on it, so riders can be told
    /// which zone they're approaching and the Zone Progression Gate can confirm they've been there before.
    /// </summary>
    public class RailTrack : MonoBehaviour
    {
        [Serializable]
        public class Station
        {
            [Tooltip("Zone index (0 = Hub / Start, 1-6 = cave zones).")]
            [Range(0, ZoneDiscovery.ZoneCount)] public int zone = 0;
            [Tooltip("World-space position (Transform anchor). If null, worldPoint is used instead.")]
            public Transform anchor;
            [Tooltip("World-space fallback if anchor isn't wired.")]
            public Vector3 worldPoint;
            [Tooltip("Human-readable label shown on hologram station signs.")]
            public string label = "";
            [Tooltip("If true, carts coming through this station stop automatically (friends can hop on / off).")]
            public bool autoStop = false;

            public Vector3 WorldPosition => anchor != null ? anchor.position : worldPoint;
        }

        [SerializeField] private RailDirection direction = RailDirection.Downbound;
        [SerializeField] private Station[] stations;
        [Tooltip("Nominal cart speed carried along this line when the pump lever is at full extension (m/s).")]
        [SerializeField] private float maxSpeed = 7.5f;

        private float[] cumulative;
        private float totalLength;

        public RailDirection Direction => direction;
        public float MaxSpeed => maxSpeed;
        public int StationCount => stations != null ? stations.Length : 0;
        public float TotalLength
        {
            get { EnsureCumulative(); return totalLength; }
        }

        private void Awake() { EnsureCumulative(); }
        private void OnValidate() { cumulative = null; }

        private void EnsureCumulative()
        {
            if (stations == null || stations.Length < 2) { cumulative = new float[] { 0f }; totalLength = 0f; return; }
            if (cumulative != null && cumulative.Length == stations.Length) return;
            cumulative = new float[stations.Length];
            cumulative[0] = 0f;
            for (int i = 1; i < stations.Length; i++)
            {
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(stations[i - 1].WorldPosition, stations[i].WorldPosition);
            }
            totalLength = cumulative[cumulative.Length - 1];
        }

        public Station GetStation(int index)
        {
            if (stations == null || index < 0 || index >= stations.Length) return null;
            return stations[index];
        }

        /// <summary>World position at <paramref name="distance"/> metres along the track from station 0.</summary>
        public Vector3 WorldAtDistance(float distance)
        {
            EnsureCumulative();
            if (stations == null || stations.Length == 0) return transform.position;
            if (stations.Length == 1) return stations[0].WorldPosition;
            distance = Mathf.Clamp(distance, 0f, totalLength);
            for (int i = 1; i < stations.Length; i++)
            {
                if (distance <= cumulative[i])
                {
                    float seg = cumulative[i] - cumulative[i - 1];
                    float t = seg <= 0.0001f ? 0f : (distance - cumulative[i - 1]) / seg;
                    return Vector3.Lerp(stations[i - 1].WorldPosition, stations[i].WorldPosition, t);
                }
            }
            return stations[stations.Length - 1].WorldPosition;
        }

        /// <summary>Unit tangent of the track at <paramref name="distance"/> (forward along the ride direction).</summary>
        public Vector3 TangentAtDistance(float distance)
        {
            EnsureCumulative();
            if (stations == null || stations.Length < 2) return transform.forward;
            distance = Mathf.Clamp(distance, 0f, totalLength);
            for (int i = 1; i < stations.Length; i++)
            {
                if (distance <= cumulative[i] + 0.0001f)
                {
                    var d = stations[i].WorldPosition - stations[i - 1].WorldPosition;
                    return d.sqrMagnitude < 1e-4f ? transform.forward : d.normalized;
                }
            }
            return (stations[stations.Length - 1].WorldPosition - stations[stations.Length - 2].WorldPosition).normalized;
        }

        /// <summary>Returns the index of the nearest downstream station from <paramref name="distance"/>.</summary>
        public int NextStationIndex(float distance)
        {
            EnsureCumulative();
            if (stations == null) return -1;
            for (int i = 0; i < stations.Length; i++) if (cumulative[i] >= distance - 0.01f) return i;
            return stations.Length - 1;
        }

        /// <summary>Distance-along-track of the station at <paramref name="index"/>.</summary>
        public float StationDistance(int index)
        {
            EnsureCumulative();
            if (cumulative == null || index < 0 || index >= cumulative.Length) return 0f;
            return cumulative[index];
        }

        /// <summary>Fills the array with points sampled along the track for rendering.</summary>
        public int SamplePoints(Vector3[] buffer, int count)
        {
            EnsureCumulative();
            if (buffer == null || count <= 0 || stations == null || stations.Length == 0) return 0;
            int n = Mathf.Min(count, buffer.Length);
            for (int i = 0; i < n; i++)
            {
                float d = n == 1 ? 0f : (i / (float)(n - 1)) * totalLength;
                buffer[i] = WorldAtDistance(d);
            }
            return n;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (stations == null || stations.Length < 2) return;
            Gizmos.color = direction == RailDirection.Downbound ? new Color(1f, 0.55f, 0.2f) : new Color(0.3f, 0.75f, 1f);
            for (int i = 1; i < stations.Length; i++)
                Gizmos.DrawLine(stations[i - 1].WorldPosition, stations[i].WorldPosition);
            foreach (var s in stations)
            {
                Gizmos.DrawWireSphere(s.WorldPosition, 0.4f);
            }
        }
#endif
    }
}
