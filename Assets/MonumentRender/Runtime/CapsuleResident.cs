using System.Collections.Generic;
using UnityEngine;

namespace MonumentRender
{
    [DisallowMultipleComponent]
    public sealed class CapsuleResident : MonoBehaviour
    {
        private enum Result { Failure, Running, Success }
        [SerializeField, Min(.01f)] private float speed = .65f;
        [SerializeField, Min(0)] private float footOffset = .15f;
        private readonly List<ResidentWaypoint> links = new List<ResidentWaypoint>();
        private ResidentWaypoint home, current, previous, target;
        private float pauseUntil, progress;
        private bool initialized, pendingInterest;
        public string CurrentBehavior { get; private set; }

        public void Initialize(ResidentWaypoint spawn)
        {
            home = spawn;
            current = previous = target = null;
            pendingInterest = false;
            initialized = true;
        }

        private static bool Available(ResidentWaypoint point) => point && point.isActiveAndEnabled;
        private void Update()
        {
            if (!initialized) return;
            // Reactive priority selector: reevaluate recovery even during a running action.
            if (Recover() != Result.Failure) return;
            if (Interact() != Result.Failure) return;
            if (Wander() != Result.Failure) return;
            CurrentBehavior = "Idle";
        }

        private Result Recover()
        {
            if (Available(current))
            {
                if (!ReferenceEquals(target, null) && !current.LeadsTo(target))
                {
                    target = null;
                    PlaceAt(current);
                    CurrentBehavior = "Return to safe waypoint";
                    return Result.Success;
                }
                return Result.Failure;
            }
            target = previous = null;
            pendingInterest = false;
            if (!Available(home))
            {
                CurrentBehavior = "Retired: no safe spawn";
                Destroy(gameObject);
                return Result.Running;
            }
            current = home;
            PlaceAt(current);
            pauseUntil = Time.time + .6f;
            CurrentBehavior = "Recover at spawn";
            return Result.Success;
        }

        private Result Interact()
        {
            if (target) return Result.Failure;
            PlaceAt(current); // Follow the AR anchor even while stopped.
            if (pendingInterest)
            {
                pendingInterest = false;
                float duration;
                switch (current.Interest)
                {
                    case ResidentWaypoint.Activity.View: duration = 2.2f; break;
                    case ResidentWaypoint.Activity.Rest: duration = 3.5f; break;
                    case ResidentWaypoint.Activity.Inspect: duration = 1.4f; break;
                    default: duration = .25f; break;
                }
                pauseUntil = Time.time + duration * Random.Range(.8f, 1.2f);
                CurrentBehavior = current.Interest == ResidentWaypoint.Activity.None ? "Pause" : current.Interest.ToString();
            }
            return Time.time < pauseUntil ? Result.Running : Result.Failure;
        }

        private Result Wander()
        {
            if (!target)
            {
                current.CollectLinks(links);
                if (links.Count > 1) links.Remove(previous);
                if (links.Count == 0) return Result.Failure;
                target = links[Random.Range(0, links.Count)];
                progress = 0;
            }
            Vector3 from = PositionAt(current), to = PositionAt(target);
            progress = Mathf.MoveTowards(progress, 1, speed * Time.deltaTime / Mathf.Max(.01f, Vector3.Distance(from, to)));
            transform.position = Vector3.Lerp(from, to, progress);
            Vector3 heading = Vector3.ProjectOnPlane(to - from, current.transform.up);
            if (heading.sqrMagnitude > .0001f)
                transform.rotation = Quaternion.LookRotation(heading, current.transform.up);
            CurrentBehavior = "Wander";
            if (progress < 1) return Result.Running;
            previous = current;
            current = target;
            target = null;
            pendingInterest = true;
            return Result.Success;
        }

        private Vector3 PositionAt(ResidentWaypoint point) => point.transform.position + point.transform.up * footOffset;
        private void PlaceAt(ResidentWaypoint point) => transform.position = PositionAt(point);
    }
}
