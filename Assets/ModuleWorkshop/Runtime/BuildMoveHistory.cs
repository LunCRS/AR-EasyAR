using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Undo stack for module transform changes. Press M to undo.
/// </summary>
public class BuildMoveHistory : MonoBehaviour
{
    const int MaxSteps = 50;

    struct Record
    {
        public BuildModule module;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;
    }

    readonly List<Record> _steps = new List<Record>(MaxSteps);
    public int Count => _steps.Count;
    public void Clear() => _steps.Clear();

    public void Push(BuildModule module)
    {
        if (module == null) return;
        var t = module.transform;
        _steps.Add(new Record
        {
            module = module,
            position = t.position,
            rotation = t.rotation,
            scale = t.localScale
        });
        if (_steps.Count > MaxSteps)
            _steps.RemoveAt(0);
    }

    public bool Undo()
    {
        while (_steps.Count > 0)
        {
            var r = _steps[_steps.Count - 1];
            _steps.RemoveAt(_steps.Count - 1);
            if (r.module == null) continue;
            r.module.transform.SetPositionAndRotation(r.position, r.rotation);
            r.module.transform.localScale = r.scale;
            r.module.transform.position = BuildBounds.ClampPosition(r.module.transform.position);
            return true;
        }
        return false;
    }

}
