namespace GarMonkz.Mining
{
    using System.Collections;
    using System.Collections.Generic;
    using GarMonkz.Networking;
    using UnityEngine;

    /// <summary>
    /// The Abyssal Kraken itself. Hidden under the trench until the Heart altar is shattered. On
    /// <see cref="Awaken"/> it rises out of the trench, roars, and starts cycling attacks across
    /// three escalating phases. Boss HP / Phase / ActiveTentacle are owned by
    /// <see cref="KrakenBossDirector"/> over Photon Fusion; the director calls back into the boss
    /// to replicate attacks so every player sees the same slam / sweep / expose play out.
    ///
    /// When no director exists (single-player sanity run), the boss self-drives: picks phase +
    /// attack, applies damage from weak-point hits locally, and showers rewards on death.
    /// </summary>
    public class AbyssalKrakenBoss : MonoBehaviour
    {
        [Header("Boss stats")]
        [SerializeField] private int maxHealth = 600;
        [SerializeField] private int tentacleCount = 6;

        [Header("Phase thresholds (fraction of max HP)")]
        [SerializeField] private float phase2At = 0.66f;
        [SerializeField] private float phase3At = 0.33f;

        [Header("Attack cadence (seconds)")]
        [SerializeField] private float phase1Delay = 5.5f;
        [SerializeField] private float phase2Delay = 3.8f;
        [SerializeField] private float phase3Delay = 2.5f;

        [Header("Body")]
        [SerializeField] private float bodyRadius = 7f;

        private KrakenBossArena arena;
        private Material tentacleMaterial;
        private Material crystalMaterial;
        private readonly List<KrakenTentacle> tentacles = new List<KrakenTentacle>();
        private Transform bodyRoot;
        private Light eye1;
        private Light eye2;
        private Coroutine driveRoutine;
        private bool slumbering = true;
        private int localAttackCounter;

        public int CurrentHealth { get; private set; }
        public int MaxHealth => maxHealth;
        public int Phase { get; private set; } = 1;
        public bool IsAwake => !slumbering;
        public bool IsDead { get; private set; }
        public IReadOnlyList<KrakenTentacle> Tentacles => tentacles;

        public float SecondsSinceAttack { get; private set; }

        public void Initialize(KrakenBossArena hostArena, Material stoneMat, Material crystalMat)
        {
            arena = hostArena;
            tentacleMaterial = stoneMat;
            crystalMaterial = crystalMat;
            CurrentHealth = maxHealth;
            BuildBody();
            BuildTentacles();
        }

        private void BuildBody()
        {
            bodyRoot = new GameObject("KrakenBody").transform;
            bodyRoot.SetParent(transform, worldPositionStays: false);
            bodyRoot.localPosition = Vector3.zero;

            // Bulbous head: three stacked spheres so it reads as an organic Kraken mass.
            for (int i = 0; i < 3; i++)
            {
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.name = $"KrakenHead{i}";
                head.transform.SetParent(bodyRoot);
                head.transform.localPosition = new Vector3(0f, i * bodyRadius * 0.5f, 0f);
                head.transform.localScale = Vector3.one * bodyRadius * (1f - i * 0.2f);
                if (tentacleMaterial != null) head.GetComponent<Renderer>().sharedMaterial = tentacleMaterial;
                var col = head.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }

            // Two glowing eye lights that pulse in time with phase intensity.
            eye1 = CreateEye(new Vector3( bodyRadius * 0.4f, bodyRadius * 1.2f,  bodyRadius * 0.6f));
            eye2 = CreateEye(new Vector3(-bodyRadius * 0.4f, bodyRadius * 1.2f,  bodyRadius * 0.6f));
        }

        private Light CreateEye(Vector3 localPos)
        {
            var go = new GameObject("KrakenEye");
            go.transform.SetParent(bodyRoot, false);
            go.transform.localPosition = localPos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.25f, 0.4f);
            light.intensity = 0f;
            light.range = 18f;
            light.shadows = LightShadows.None;
            return light;
        }

        private void BuildTentacles()
        {
            float r = arena != null ? arena.ArenaRadius - 1.5f : 18f;
            for (int i = 0; i < tentacleCount; i++)
            {
                float angle = (i / (float)tentacleCount) * Mathf.PI * 2f + 0.12f;
                var local = new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                var go = new GameObject($"KrakenTentacle{i}");
                go.transform.SetParent(transform, worldPositionStays: false);
                var tent = go.AddComponent<KrakenTentacle>();
                tent.Initialize(this, i, local, tentacleMaterial, crystalMaterial);
                tentacles.Add(tent);
            }
        }

        public void SetSlumbering(bool on)
        {
            slumbering = on;
            if (eye1 != null) eye1.intensity = on ? 0f : 3.2f;
            if (eye2 != null) eye2.intensity = on ? 0f : 3.2f;
        }

        // ---------------------------------------------------------- awaken / drive

        public void Awaken()
        {
            if (!slumbering || IsDead) return;
            slumbering = false;
            CurrentHealth = maxHealth;
            Phase = 1;
            IsDead = false;

            // Roar + screen shake + lit eyes.
            if (eye1 != null) eye1.intensity = 3.2f;
            if (eye2 != null) eye2.intensity = 3.2f;
            MiningFeedback.Play(MiningSound.Rumble, bodyRoot.position, 1f);
            MiningFeedback.Play(MiningSound.Siren, bodyRoot.position, 0.9f);
            CameraShake.Shake(bodyRoot.position, 80f, 1.5f, 1.8f);

            // Only the state authority (or a single-player session) runs the attack drive.
            var director = KrakenBossDirector.Instance;
            if (director == null || director.HasStateAuthority)
            {
                if (driveRoutine != null) StopCoroutine(driveRoutine);
                driveRoutine = StartCoroutine(DriveAttacks());
            }
        }

        private IEnumerator DriveAttacks()
        {
            SecondsSinceAttack = 0f;
            // Brief dramatic pause after awakening.
            yield return new WaitForSeconds(2.5f);

            while (!IsDead && !slumbering)
            {
                float delay = Phase switch
                {
                    1 => phase1Delay,
                    2 => phase2Delay,
                    _ => phase3Delay,
                };

                // Choose this beat's attack from phase-appropriate pool.
                var attack = ChooseAttack();
                // Choose a random tentacle not already busy.
                int tentacleIndex = PickIdleTentacle();
                Vector3 target = PickTargetWorldPoint();

                var director = KrakenBossDirector.Instance;
                if (director != null)
                    director.RPC_PlayAttack(tentacleIndex, (int)attack, target);
                else
                    PlayAttack(tentacleIndex, (int)attack, target);

                // Stagger a second tentacle in phase 3 so the fight ramps up.
                if (Phase >= 3 && Random.value < 0.5f)
                {
                    yield return new WaitForSeconds(0.6f);
                    int second = PickIdleTentacle();
                    Vector3 t2 = PickTargetWorldPoint();
                    var secondAttack = Random.value < 0.5f ? KrakenTentacle.AttackKind.Sweep : KrakenTentacle.AttackKind.Slam;
                    if (director != null) director.RPC_PlayAttack(second, (int)secondAttack, t2);
                    else PlayAttack(second, (int)secondAttack, t2);
                }

                yield return new WaitForSeconds(delay);
            }
        }

        private KrakenTentacle.AttackKind ChooseAttack()
        {
            localAttackCounter++;
            switch (Phase)
            {
                case 1:
                    // Mostly slams + the occasional expose.
                    return (localAttackCounter % 4 == 3) ? KrakenTentacle.AttackKind.Expose : KrakenTentacle.AttackKind.Slam;
                case 2:
                    // Slams + sweeps + expose.
                    if (localAttackCounter % 5 == 4) return KrakenTentacle.AttackKind.Expose;
                    return (localAttackCounter % 2 == 0) ? KrakenTentacle.AttackKind.Sweep : KrakenTentacle.AttackKind.Slam;
                default:
                    // Phase 3: everything, more sweeps, more exposes.
                    int r = localAttackCounter % 3;
                    return r == 0 ? KrakenTentacle.AttackKind.Sweep
                         : r == 1 ? KrakenTentacle.AttackKind.Slam
                                  : KrakenTentacle.AttackKind.Expose;
            }
        }

        private int PickIdleTentacle()
        {
            for (int tries = 0; tries < 12; tries++)
            {
                int i = Random.Range(0, tentacles.Count);
                if (!tentacles[i].IsAttacking) return i;
            }
            return Random.Range(0, tentacles.Count);
        }

        private Vector3 PickTargetWorldPoint()
        {
            if (arena == null) return transform.position + Vector3.up * 2f;
            float r = Random.Range(2f, arena.ArenaRadius - 4f);
            float a = Random.Range(0f, Mathf.PI * 2f);
            return arena.ArenaCentre + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }

        /// <summary>Called by the director (or locally in offline mode) to play an attack on every client.</summary>
        public void PlayAttack(int tentacleIndex, int kind, Vector3 worldTarget)
        {
            if (IsDead || slumbering) return;
            if (tentacleIndex < 0 || tentacleIndex >= tentacles.Count) return;
            var kindEnum = (KrakenTentacle.AttackKind)Mathf.Clamp(kind, 0, 2);
            tentacles[tentacleIndex].BeginAttack(kindEnum, worldTarget);
            SecondsSinceAttack = 0f;
        }

        // ---------------------------------------------------------- damage / phase / death

        /// <summary>Apply a damage amount (used by both the director and local offline mode).</summary>
        public void LocalDamage(int amount)
        {
            if (IsDead || slumbering) return;
            CurrentHealth = Mathf.Max(0, CurrentHealth - amount);
            RefreshPhaseFromHealth();
            if (CurrentHealth == 0) BeginDeath();
        }

        /// <summary>Director feeds authoritative HP each tick in a Fusion session.</summary>
        public void ApplyNetworkHealth(int health, int phase, bool dead)
        {
            CurrentHealth = health;
            Phase = phase;
            if (dead && !IsDead) BeginDeath();
        }

        private void RefreshPhaseFromHealth()
        {
            float frac = (float)CurrentHealth / maxHealth;
            int newPhase = frac <= phase3At ? 3 : (frac <= phase2At ? 2 : 1);
            if (newPhase != Phase)
            {
                Phase = newPhase;
                MiningFeedback.Play(MiningSound.Rumble, transform.position, 1f);
                if (eye1 != null) eye1.color = Phase == 3 ? new Color(1f, 0.1f, 0.2f) : Phase == 2 ? new Color(1f, 0.4f, 0.1f) : new Color(1f, 0.25f, 0.4f);
                if (eye2 != null) eye2.color = eye1 != null ? eye1.color : Color.red;
            }
        }

        private void BeginDeath()
        {
            IsDead = true;
            if (driveRoutine != null) StopCoroutine(driveRoutine);
            foreach (var t in tentacles) t.ForceReset();
            MiningFeedback.Play(MiningSound.Explosion, transform.position, 1f);
            MiningFeedback.Play(MiningSound.Shatter, transform.position, 1f);
            CameraShake.Shake(transform.position, 120f, 1.5f, 2.4f);
            StartCoroutine(DeathSequence());
        }

        private IEnumerator DeathSequence()
        {
            float t = 0f;
            var startIntensity1 = eye1 != null ? eye1.intensity : 0f;
            var startIntensity2 = eye2 != null ? eye2.intensity : 0f;
            while (t < 1.5f)
            {
                float k = 1f - t / 1.5f;
                if (eye1 != null) eye1.intensity = startIntensity1 * k;
                if (eye2 != null) eye2.intensity = startIntensity2 * k;
                t += Time.deltaTime;
                yield return null;
            }

            // Fire the reward shower once; the director / arena takes care of money + loot.
            KrakenBossRewards.ShowerRewards(arena);

            // Return to slumber + cool down the Heart altar.
            slumbering = true;
            if (arena != null && arena.Heart != null) arena.Heart.BeginLocalCooldown();

            // Wait out the cooldown then come back.
            yield return new WaitForSeconds(arena != null && arena.Heart != null ? arena.Heart.LocalCooldownSeconds : 180f);
            IsDead = false;
            CurrentHealth = maxHealth;
            Phase = 1;
            SetSlumbering(true);
        }

        private void Update()
        {
            if (!slumbering && !IsDead) SecondsSinceAttack += Time.deltaTime;
            // Subtle eye pulse so even the slumbering Kraken has presence once lit.
            if (eye1 != null && eye1.intensity > 0.01f)
            {
                float k = 1f + 0.12f * Mathf.Sin(Time.time * 3f);
                float baseI = Phase == 3 ? 4.5f : Phase == 2 ? 3.8f : 3.2f;
                eye1.intensity = baseI * k;
                if (eye2 != null) eye2.intensity = baseI * k;
            }
        }
    }
}
