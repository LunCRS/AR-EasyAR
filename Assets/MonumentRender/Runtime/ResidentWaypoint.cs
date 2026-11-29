using System.Collections.Generic;
using UnityEngine;

namespace MonumentRender
{
    public sealed class ResidentWaypoint : MonoBehaviour
    {
        public enum Activity { None, View, Rest, Inspect }
        [SerializeField] private Activity activity;
        [SerializeField] private ResidentWaypoint[] authoredLinks = new ResidentWaypoint[0];
        private readonly HashSet<ResidentWaypoint> snappedLinks = new HashSet<ResidentWaypoint>();
        public Activity Interest => activity;

        // Authored links are for paths within the same module. Snap links are bidirectional.
        public void SetSnapLink(ResidentWaypoint other, bool connected)
        {
            if (!other || other == this) return;
            if (connected) { snappedLinks.Add(other); other.snappedLinks.Add(this); }
            else { snappedLinks.Remove(other); other.snappedLinks.Remove(this); }
        }

        public bool LeadsTo(ResidentWaypoint other)
        {
            if (!isActiveAndEnabled || !other || !other.isActiveAndEnabled || other == this) return false;
            if (snappedLinks.Contains(other)) return true;
            foreach (var point in authoredLinks) if (point == other) return true;
            return false;
        }

        internal void CollectLinks(List<ResidentWaypoint> result)
        {
            result.Clear();
            foreach (var point in authoredLinks)
                if (LeadsTo(point) && !result.Contains(point)) result.Add(point);
            foreach (var point in snappedLinks)
                if (LeadsTo(point) && !result.Contains(point)) result.Add(point);
        }

        private void OnDisable()
        {
            foreach (var point in snappedLinks)
                if (point) point.snappedLinks.Remove(this);
            snappedLinks.Clear();
        }
    }
}
