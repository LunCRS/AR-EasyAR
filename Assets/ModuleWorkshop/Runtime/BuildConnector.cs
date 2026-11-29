using UnityEngine;

/// <summary>
/// A connection face socket. Place manually on modules.
/// Local +Z (transform.forward) should point outward from the module.
/// </summary>
public class BuildConnector : MonoBehaviour
{
    public ConnectorKind kind = ConnectorKind.Side;

    [Tooltip("Optional visual size of the face plate")]
    public Vector2 faceSize = new Vector2(0.1f, 0.1f);

    public BuildModule Owner { get; private set; }

    public Vector3 WorldPosition => transform.position;
    public Vector3 OutwardNormal => transform.forward;

    public void BindOwner(BuildModule owner)
    {
        Owner = owner;
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Color c = kind == ConnectorKind.TopBottom
            ? new Color(0.2f, 0.8f, 1f, 0.85f)
            : new Color(1f, 0.75f, 0.2f, 0.85f);
        Gizmos.color = c;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(faceSize.x, faceSize.y, 0.002f));
        Gizmos.DrawLine(Vector3.zero, Vector3.forward * 0.03f);
    }
#endif
}
