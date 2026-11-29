using UnityEngine;

public sealed class WorkshopOrbitCamera : MonoBehaviour
{
    public ModuleWorkshopController Controller;
    public Vector3 Pivot = new Vector3(0, .05f, 0);
    public float Distance = .6f, Yaw = 45, Pitch = 35;
    private void LateUpdate()
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        if (Input.GetMouseButton(2))
        {
            Yaw += Input.GetAxis("Mouse X") * .25f * 180;
            Pitch = Mathf.Clamp(Pitch - Input.GetAxis("Mouse Y") * .25f * 180, 10, 80);
        }
        if (!Controller.HasSelection) Distance = Mathf.Clamp(Distance - Input.GetAxis("Mouse ScrollWheel") * .08f * 10, .2f, 2);
#endif
        ApplyPose();
    }
    public void ApplyPose()
    {
        transform.position = Pivot + Quaternion.Euler(Pitch, Yaw, 0) * (Vector3.back * Distance);
        transform.LookAt(Pivot);
    }
}
