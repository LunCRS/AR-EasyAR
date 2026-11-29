using UnityEngine;

// Translation-only face snapping from the original ModuleDragSnap algorithm.
public sealed class ModuleSnapper : MonoBehaviour
{
    public float NormalDistance = .06f, LateralDistance = .12f, ParallelDot = -.85f;
    public Vector3 Position(BuildModule module, Vector3 proposed)
    {
        proposed = BuildBounds.ClampPosition(proposed);
        Vector3 offset = proposed - module.transform.position;
        BuildConnector bestSelf = null, bestOther = null;
        float bestScore = float.PositiveInfinity;
        foreach (var other in FindObjectsOfType<BuildModule>())
        {
            if (other == module || other.gameObject.scene != module.gameObject.scene) continue;
            foreach (var self in module.connectors)
            foreach (var target in other.connectors)
            {
                if (!self || !target || self.kind != target.kind) continue;
                float align = Vector3.Dot(self.OutwardNormal.normalized, target.OutwardNormal.normalized);
                if (align > ParallelDot) continue;
                Vector3 n = target.OutwardNormal.normalized;
                Vector3 delta = self.WorldPosition + offset - target.WorldPosition;
                float signed = Vector3.Dot(delta, n), normal = Mathf.Abs(signed);
                float lateral = (delta - n * signed).magnitude;
                if (normal > NormalDistance || lateral > LateralDistance) continue;
                float score = normal * 2 + lateral * .25f + (align + 1) * .05f;
                if (score >= bestScore) continue;
                bestScore = score; bestSelf = self; bestOther = target;
            }
        }
        if (!bestSelf) return proposed;
        Vector3 normalVector = bestOther.OutwardNormal.normalized;
        for (int pass = 0; pass < 2; pass++)
        {
            float separation = Vector3.Dot(bestSelf.WorldPosition + proposed - module.transform.position - bestOther.WorldPosition, normalVector);
            proposed = BuildGrid.Snap(proposed - normalVector * separation);
        }
        return BuildBounds.ClampPosition(proposed);
    }
}
