using UnityEngine;
using UnityEngine.EventSystems;

// One consumer for selection, drag, scroll, keyboard and undo. No hand/camera service dependency.
public sealed class ModuleWorkshopController : MonoBehaviour
{
    public Camera WorldCamera;
    public BuildMoveHistory History;
    public ModuleSnapper Snapper;
    public BuildModule Selected { get; private set; }
    public BuildModule Dragging { get; private set; }
    public bool HasSelection => Selected;
    private Vector3 grabOffset;
    private Plane plane;
    private float planeHeight, scrollAccum;
    private bool freeMode, undoPushed;

    private void Update()
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        if (!WorldCamera) return;
        if (Input.GetKeyDown(KeyCode.M)) { EndDrag(false); History.Undo(); return; }
        if (Input.GetMouseButtonDown(0) && !Input.GetMouseButton(2) && !ModuleWorkshopHUD.ContainsPointer(Input.mousePosition) &&
            !(EventSystem.current && EventSystem.current.IsPointerOverGameObject()))
        {
            Physics.SyncTransforms();
            var ray = WorldCamera.ScreenPointToRay(Input.mousePosition);
            Select(Physics.Raycast(ray, out var hit, 200) ? hit.collider.GetComponentInParent<BuildModule>() : null);
            if (Selected) BeginDrag(ray);
        }
        if (Dragging && Input.GetMouseButtonUp(0)) EndDrag(true);
        if (Input.GetMouseButton(2)) return;
        if (Selected)
        {
            float notches = Input.mouseScrollDelta.y;
            if (Mathf.Abs(notches) < .01f) notches = Input.GetAxisRaw("Mouse ScrollWheel") / .1f;
            scrollAccum += notches;
            int steps = (int)(scrollAccum / 5f);
            if (steps != 0)
            {
                scrollAccum -= steps * 5f;
                if (Dragging) ApplyDragPosition(Selected.transform.position + Vector3.up * steps * BuildGrid.CellSize);
                else Nudge(steps);
                planeHeight = Selected.transform.position.y;
                if (Dragging) RebuildPlane(WorldCamera.ScreenPointToRay(Input.mousePosition), true);
            }
            if (!Dragging)
            {
                if (Input.GetKeyDown(KeyCode.E)) Nudge(1);
                if (Input.GetKeyDown(KeyCode.Q)) Nudge(-1);
                if (Input.GetKeyDown(KeyCode.A)) Scale(.01f);
                if (Input.GetKeyDown(KeyCode.I)) Scale(-.01f);
                if (Input.GetKeyDown(KeyCode.S)) Rotate();
            }
        }
        if (Dragging && Input.GetMouseButton(0))
        {
            var ray = WorldCamera.ScreenPointToRay(Input.mousePosition);
            bool free = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (free != freeMode) { freeMode = free; RebuildPlane(ray, true); }
            if (plane.Raycast(ray, out float distance))
            {
                Vector3 point = BuildGrid.Snap(ray.GetPoint(distance) + grabOffset);
                if (!freeMode) point.y = planeHeight;
                ApplyDragPosition(point);
            }
        }
#endif
    }
    public void Select(BuildModule module)
    {
        if (Selected == module) return;
        EndDrag(false);
        if (Selected) Selected.SetHighlighted(false);
        Selected = module; scrollAccum = 0;
        if (Selected) Selected.SetHighlighted(true);
    }
    private void BeginDrag(Ray ray)
    {
        Dragging = Selected; Dragging.IsDragging = true; undoPushed = false;
        planeHeight = Dragging.transform.position.y;
        freeMode = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        RebuildPlane(ray, true);
    }
    private void RebuildPlane(Ray ray, bool resetOffset)
    {
        if (!Dragging) return;
        plane = freeMode ? new Plane(-WorldCamera.transform.forward, Dragging.transform.position) :
            new Plane(Vector3.up, new Vector3(0, planeHeight, 0));
        if (resetOffset && plane.Raycast(ray, out float distance)) grabOffset = Dragging.transform.position - ray.GetPoint(distance);
    }
    private void ApplyDragPosition(Vector3 requested)
    {
        Vector3 next = Snapper.Position(Dragging, requested);
        if ((next - Dragging.transform.position).sqrMagnitude < .00000001f) return;
        if (!undoPushed) { History.Push(Dragging); undoPushed = true; }
        Dragging.transform.position = next; planeHeight = next.y;
    }
    private void EndDrag(bool snap)
    {
        if (!Dragging) return;
        if (snap) ApplyDragPosition(Dragging.transform.position);
        Dragging.IsDragging = false; Dragging = null; undoPushed = false; scrollAccum = 0;
    }
    public void Nudge(int cells)
    {
        if (!Selected || Dragging) return;
        Vector3 next = Snapper.Position(Selected, Selected.transform.position + Vector3.up * cells * BuildGrid.CellSize);
        if (next == Selected.transform.position) return;
        History.Push(Selected); Selected.transform.position = next;
    }
    public void Scale(float delta)
    {
        if (!Selected || Dragging) return;
        Vector3 scale = Selected.transform.localScale;
        float current = (scale.x + scale.y + scale.z) / 3;
        float next = Mathf.Clamp(BuildGrid.SnapScale(current + delta), .05f, 5);
        if (Mathf.Approximately(current, next)) return;
        History.Push(Selected); Selected.transform.localScale = current < .0001f ? Vector3.one * next : scale * (next / current);
        Selected.transform.position = BuildBounds.ClampPosition(Selected.transform.position);
    }
    public void Rotate()
    {
        if (!Selected || Dragging) return;
        History.Push(Selected); Selected.transform.Rotate(0, 90, 0, Space.World);
        Selected.transform.position = BuildBounds.ClampPosition(Selected.transform.position);
    }
    public void Undo() { EndDrag(false); History.Undo(); }
    private void OnApplicationFocus(bool focus) { if (!focus) EndDrag(false); }
    private void OnDisable() { EndDrag(false); Select(null); }
}
