using System.Collections.Generic;
using UnityEngine;

namespace CityBuilder
{
    public sealed class CityResidentController
    {
        private sealed class Walker
        {
            public ResidentView View;
            public ResidentBehaviorState State = ResidentBehaviorState.Wait;
            public Vector2 Target;
            public bool HasTarget;
            public float Remaining;
            public float RetryIn;
            public Walker Partner;
            public Walker YieldPartner;
            public bool HasInterestPoint;
            public Vector2Int InterestCell;
            public bool ReturnToVisit;
            public float VisitRemaining;
            public bool HasRecoveryTarget;
        }

        private readonly CityModel model;
        private readonly CityBuilderSettings settings;
        private readonly System.Random random;
        private readonly List<Walker> walkers = new List<Walker>();
        private readonly HashSet<Vector2Int> reservedInterestPoints = new HashSet<Vector2Int>();
        private readonly Transform root;
        private float ambientTimer = 6f;
        public CityResidentNavigation Navigation { get; } = new CityResidentNavigation();
        public NpcDialogueService Dialogue { get; set; }
        public bool IsVisible => root && root.gameObject.activeSelf;
        public int VisibleCount
        {
            get { int count = 0; foreach (var walker in walkers) if (IsVisible && walker.View.gameObject.activeSelf) count++; return count; }
        }
        public Transform Root => root;

        public void ShowSpeechBubble(NpcBubble bubble)
        {
            if (bubble == null) return;
            for (int i = 0; i < walkers.Count; i++)
                if (walkers[i].View && walkers[i].View.Record != null && walkers[i].View.Record.Id == bubble.NpcId)
                { walkers[i].View.ShowSpeech(bubble.DisplayName + "  \"" + bubble.Text + "\"", Color.white); return; }
        }

        public CityResidentController(CityModel city, CityBuilderSettings config, Transform world)
        {
            model = city; settings = config; random = new System.Random(config.RandomSeed + 6473);
            root = new GameObject("Residents").transform; root.SetParent(world, false);
            root.gameObject.SetActive(false); Navigation.Rebuild(model, settings.CellSize);
        }

        public void Hide() { if (root) root.gameObject.SetActive(false); }
        public void Show()
        {
            Navigation.Rebuild(model, settings.CellSize);
            root.gameObject.SetActive(true); EnsureViews();
            foreach (var walker in walkers)
            {
                ResetInteractions(walker);
                Place(walker, null, true);
            }
        }

        public void SynchronizeCity()
        {
            Navigation.Rebuild(model, settings.CellSize);
            if (!IsVisible) return;
            foreach (var walker in walkers)
            {
                if (!walker.View.gameObject.activeSelf) continue;
                if (walker.State == ResidentBehaviorState.Recover) continue;
                if (!Navigation.IsWalkable(walker.View.GroundPosition) ||
                    (walker.HasTarget && !Navigation.CanTravel(walker.View.GroundPosition, walker.Target)) ||
                    (walker.State == ResidentBehaviorState.Visit && !Navigation.IsInterestPointAvailable(walker.InterestCell)))
                    BeginRecovery(walker);
            }
            EnsureViews();
        }

        private void EnsureViews()
        {
            if (settings.ResidentPrefabs == null || settings.ResidentPrefabs.Length == 0) return;
            while (walkers.Count < model.Population.Count)
            {
                var record = model.Population.Records[walkers.Count];
                var prefab = settings.ResidentPrefabs[record.Expression % settings.ResidentPrefabs.Length];
                if (!prefab || !prefab.GetComponent<ResidentView>())
                { Debug.LogError("[CityBuilder] Resident prefab or ResidentView missing."); return; }
                var view = Object.Instantiate(prefab, root).GetComponent<ResidentView>();
                view.name = "Resident " + record.Id; view.Initialize(record, settings);
                var walker = new Walker { View = view }; walkers.Add(walker);
                Place(walker, null, true);
            }
        }

        private bool Place(Walker walker, Vector2? near, bool entrance)
        {
            ResetInteractions(walker);
            walker.HasTarget = false; walker.RetryIn = 0; walker.Remaining = 0;
            if (!Navigation.TryFindFreePosition(random, near, out var point))
            { walker.View.gameObject.SetActive(false); walker.RetryIn = .35f; SetState(walker, ResidentBehaviorState.Wait); return false; }
            if (entrance || !walker.View.gameObject.activeSelf) walker.View.Appear(point);
            else walker.View.SetGroundPosition(point);
            SetState(walker, ResidentBehaviorState.Wait);
            walker.Remaining = RandomRange(.3f, .9f);
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (!IsVisible || !root.gameObject.activeInHierarchy) return;
            ambientTimer -= deltaTime;
            if (ambientTimer <= 0 && Dialogue != null && walkers.Count > 0)
            {
                ambientTimer = 7f + (float)random.NextDouble() * 6f;
                var candidates = walkers.FindAll(w => w.View && w.View.gameObject.activeSelf && w.State != ResidentBehaviorState.Social && w.State != ResidentBehaviorState.Recover);
                if (candidates.Count > 0) Dialogue.PlayAmbientSolo(candidates[random.Next(candidates.Count)].View.Record);
            }

            // Route failure always interrupts pair activity before yield or social logic.
            foreach (var walker in walkers)
            {
                walker.RetryIn -= deltaTime;
                if (!walker.View.gameObject.activeSelf) continue;
                if (walker.State == ResidentBehaviorState.Recover) continue;
                if (!Navigation.IsWalkable(walker.View.GroundPosition) ||
                    (walker.HasTarget && !Navigation.CanTravel(walker.View.GroundPosition, walker.Target)) ||
                    (walker.State == ResidentBehaviorState.Visit && !Navigation.IsInterestPointAvailable(walker.InterestCell)))
                    BeginRecovery(walker);
            }

            foreach (var walker in walkers)
            {
                if (!walker.View.gameObject.activeSelf) continue;
                if (walker.State != ResidentBehaviorState.Recover) continue;
                if (walker.View.AnimateRecovery(deltaTime))
                {
                    walker.HasTarget = false;
                    walker.HasRecoveryTarget = false;
                    SetState(walker, ResidentBehaviorState.Wait);
                    if (walker.View.gameObject.activeSelf) walker.Remaining = .15f;
                    else walker.RetryIn = .35f;
                }
            }

            foreach (var walker in walkers)
            {
                if (walker.View.gameObject.activeSelf) continue;
                if (walker.RetryIn <= 0 && Place(walker, null, true)) continue;
            }

            ResolveYields();
            ResolveSocials();

            foreach (var walker in walkers)
            {
                var view = walker.View;
                if (!view.gameObject.activeSelf) continue;
                if (view.IsAppearing) { view.Animate(deltaTime, Vector2.zero, false); continue; }

                if (walker.State == ResidentBehaviorState.Wait)
                {
                    walker.Remaining -= deltaTime;
                    if (walker.Remaining <= 0) StartWalking(walker);
                }
                else if (walker.State == ResidentBehaviorState.Visit)
                {
                    walker.Remaining -= deltaTime;
                    if (walker.Remaining <= 0)
                    {
                        ReleaseInterestPoint(walker);
                        SetState(walker, ResidentBehaviorState.Walk);
                    }
                }
                else if (walker.State == ResidentBehaviorState.Social)
                {
                    walker.Remaining -= deltaTime;
                    if (walker.Remaining <= 0) EndSocial(walker);
                }
                else if (walker.State == ResidentBehaviorState.Yield)
                {
                    if (walker.YieldPartner == null || !walker.YieldPartner.View.gameObject.activeSelf ||
                        Vector2.Distance(view.GroundPosition, walker.YieldPartner.View.GroundPosition) > .52f)
                        EndYield(walker);
                }

                if (walker.State == ResidentBehaviorState.Walk && !walker.HasTarget)
                    StartWalking(walker);

                bool moving = walker.State == ResidentBehaviorState.Walk && walker.HasTarget;
                Vector2 direction = moving ? walker.Target - view.GroundPosition : Vector2.zero;
                if (moving)
                {
                    view.SetGroundPosition(Vector2.MoveTowards(view.GroundPosition, walker.Target, .65f * deltaTime));
                    if ((view.GroundPosition - walker.Target).sqrMagnitude < .000001f)
                    {
                        walker.HasTarget = false;
                        if (walker.HasInterestPoint)
                        {
                            SetState(walker, ResidentBehaviorState.Visit);
                            walker.Remaining = RandomRange(1.5f, 3.5f);
                            walker.VisitRemaining = walker.Remaining;
                        }
                    }
                }
                view.Animate(deltaTime, direction, moving && direction.sqrMagnitude > .000001f);
            }
        }

        private void StartWalking(Walker walker)
        {
            if (walker.State != ResidentBehaviorState.Walk) SetState(walker, ResidentBehaviorState.Walk);
            walker.HasTarget = false;
            if (random.NextDouble() < .24 && Navigation.TryChooseInterestPoint(walker.View.GroundPosition,
                    random, reservedInterestPoints, out walker.Target, out walker.InterestCell))
            {
                reservedInterestPoints.Add(walker.InterestCell);
                walker.HasInterestPoint = true;
                walker.HasTarget = true;
                return;
            }
            if (Navigation.TryChooseTarget(walker.View.GroundPosition, random, out walker.Target))
            {
                walker.HasInterestPoint = false;
                walker.HasTarget = true;
                return;
            }
            ReleaseInterestPoint(walker);
            SetState(walker, ResidentBehaviorState.Wait);
            walker.Remaining = RandomRange(.25f, .6f);
        }

        private void ResolveYields()
        {
            // A stationary social pair can also block a narrow crossing. Resolve it
            // before ordinary social invitations, and detach only the resident that yields.
            for (int i = 0; i < walkers.Count; i++)
            {
                var social = walkers[i];
                if (social.State != ResidentBehaviorState.Social || social.Partner == null ||
                    social.YieldPartner != null || social.View.Record.Id < social.Partner.View.Record.Id) continue;
                for (int j = 0; j < walkers.Count; j++)
                {
                    var approaching = walkers[j];
                    if (approaching == social || approaching == social.Partner ||
                        !approaching.View.gameObject.activeSelf || !approaching.HasTarget ||
                        approaching.YieldPartner != null ||
                        (approaching.State != ResidentBehaviorState.Walk && approaching.State != ResidentBehaviorState.Visit)) continue;
                    Vector2 toSocial = social.View.GroundPosition - approaching.View.GroundPosition;
                    if (toSocial.sqrMagnitude > .36f * .36f || toSocial.sqrMagnitude < .000001f) continue;
                    Vector2 direction = (approaching.Target - approaching.View.GroundPosition).normalized;
                    if (Vector2.Dot(direction, toSocial.normalized) < .65f) continue;
                    Walker yielding = social.View.Record.Id > approaching.View.Record.Id ? social : approaching;
                    Walker passing = yielding == social ? approaching : social;
                    if (StartYield(yielding, passing)) break;
                }
            }

            for (int i = 0; i < walkers.Count; i++)
            {
                var first = walkers[i];
                if (!CanWalkOrVisit(first) || !first.HasTarget) continue;
                for (int j = i + 1; j < walkers.Count; j++)
                {
                    var second = walkers[j];
                    if (!CanWalkOrVisit(second) || !second.HasTarget) continue;
                    Vector2 delta = second.View.GroundPosition - first.View.GroundPosition;
                    if (delta.sqrMagnitude > .36f * .36f) continue;
                    Vector2 a = (first.Target - first.View.GroundPosition).normalized;
                    Vector2 b = (second.Target - second.View.GroundPosition).normalized;
                    if (Vector2.Dot(a, b) > -.65f) continue;
                    // Stable lower-ID right of way prevents both residents from stopping.
                    Walker yielding = first.View.Record.Id > second.View.Record.Id ? first : second;
                    Walker passing = yielding == first ? second : first;
                    if (yielding.State == ResidentBehaviorState.Social || yielding.State == ResidentBehaviorState.Recover) continue;
                    if (StartYield(yielding, passing)) break;
                }
            }
        }

        private bool StartYield(Walker yielding, Walker passing)
        {
            if (yielding.YieldPartner != null || passing.YieldPartner != null) return false;
            if (yielding.State == ResidentBehaviorState.Social)
            {
                // Break both sides of the interaction before changing one side to Yield.
                // The other resident resumes a pending interest-point stay when possible.
                var partner = yielding.Partner;
                yielding.Partner = null;
                yielding.ReturnToVisit = yielding.ReturnToVisit && yielding.HasInterestPoint;
                if (partner != null && partner.Partner == yielding)
                {
                    partner.Partner = null;
                    ResumeAfterSocial(partner);
                }
            }
            yielding.YieldPartner = passing;
            passing.YieldPartner = yielding;
            SetState(yielding, ResidentBehaviorState.Yield);
            return true;
        }

        private void ResolveSocials()
        {
            for (int i = 0; i < walkers.Count; i++)
            {
                var first = walkers[i];
                if (!CanWalkOrVisit(first)) continue;
                for (int j = i + 1; j < walkers.Count; j++)
                {
                    var second = walkers[j];
                    if (!CanWalkOrVisit(second) || first.Partner == second || second.Partner == first) continue;
                    if (Vector2.Distance(first.View.GroundPosition, second.View.GroundPosition) > .24f) continue;
                    if (random.NextDouble() > .7) continue;
                    StartSocial(first, second);
                    break;
                }
            }
        }

        private void StartSocial(Walker first, Walker second)
        {
            PrepareSocialMember(first);
            PrepareSocialMember(second);
            first.Partner = second; second.Partner = first;
            float duration = RandomRange(1.2f, 2.4f);
            first.Remaining = second.Remaining = duration;
            SetState(first, ResidentBehaviorState.Social);
            SetState(second, ResidentBehaviorState.Social);
            Dialogue?.PlayGroupIdle(new[] { first.View.Record, second.View.Record });
        }

        private void PrepareSocialMember(Walker walker)
        {
            walker.ReturnToVisit = walker.State == ResidentBehaviorState.Visit;
            if (walker.ReturnToVisit) walker.VisitRemaining = walker.Remaining;
            else ReleaseInterestPoint(walker);
            walker.HasTarget = false;
        }

        private void EndSocial(Walker walker)
        {
            var partner = walker.Partner;
            walker.Partner = null;
            ResumeAfterSocial(walker);
            if (partner != null && partner.Partner == walker)
            {
                partner.Partner = null;
                ResumeAfterSocial(partner);
            }
        }

        private void ResumeAfterSocial(Walker walker)
        {
            if (walker.ReturnToVisit && walker.HasInterestPoint &&
                Navigation.IsInterestPointAvailable(walker.InterestCell) && walker.VisitRemaining > 0)
            {
                walker.ReturnToVisit = false;
                SetState(walker, ResidentBehaviorState.Visit);
                walker.Remaining = walker.VisitRemaining;
            }
            else
            {
                walker.ReturnToVisit = false;
                ReleaseInterestPoint(walker);
                SetState(walker, ResidentBehaviorState.Walk);
            }
        }

        private void BeginRecovery(Walker walker)
        {
            if (walker.State == ResidentBehaviorState.Recover) return;
            DetachSocial(walker);
            EndYield(walker);
            ReleaseInterestPoint(walker);
            walker.HasTarget = false;
            walker.Remaining = 0;
            walker.HasRecoveryTarget = Navigation.TryFindFreePosition(random, walker.View.GroundPosition, out var safe);
            walker.View.BeginRecovery(safe, walker.HasRecoveryTarget);
            SetState(walker, ResidentBehaviorState.Recover);
        }

        private void DetachSocial(Walker walker)
        {
            var partner = walker.Partner;
            walker.Partner = null;
            walker.ReturnToVisit = false;
            if (partner == null || partner.Partner != walker) return;
            partner.Partner = null;
            ResumeAfterSocial(partner);
        }

        private void EndYield(Walker walker)
        {
            if (walker.State != ResidentBehaviorState.Yield && walker.YieldPartner == null) return;
            var partner = walker.YieldPartner;
            walker.YieldPartner = null;
            if (partner != null && partner.YieldPartner == walker) partner.YieldPartner = null;
            if (walker.State == ResidentBehaviorState.Yield)
            {
                if (walker.ReturnToVisit && walker.HasInterestPoint &&
                    Navigation.IsInterestPointAvailable(walker.InterestCell) && walker.VisitRemaining > 0)
                {
                    walker.ReturnToVisit = false;
                    SetState(walker, ResidentBehaviorState.Visit);
                    walker.Remaining = walker.VisitRemaining;
                }
                else
                {
                    walker.ReturnToVisit = false;
                    ReleaseInterestPoint(walker);
                    SetState(walker, ResidentBehaviorState.Walk);
                }
            }
        }

        private void ResetInteractions(Walker walker)
        {
            DetachSocial(walker);
            EndYield(walker);
            ReleaseInterestPoint(walker);
            walker.ReturnToVisit = false;
        }

        private void ReleaseInterestPoint(Walker walker)
        {
            if (walker.HasInterestPoint) reservedInterestPoints.Remove(walker.InterestCell);
            walker.HasInterestPoint = false;
        }

        private static bool CanWalkOrVisit(Walker walker)
        {
            return walker.View.gameObject.activeSelf && walker.Partner == null && walker.YieldPartner == null && walker.State != ResidentBehaviorState.Yield &&
                walker.State != ResidentBehaviorState.Recover &&
                (walker.State == ResidentBehaviorState.Walk || walker.State == ResidentBehaviorState.Visit);
        }

        private static void SetState(Walker walker, ResidentBehaviorState state)
        {
            walker.State = state;
            walker.View.SetBehaviorState(state);
        }

        private float RandomRange(float minimum, float maximum) =>
            Mathf.Lerp(minimum, maximum, (float)random.NextDouble());
    }
}
