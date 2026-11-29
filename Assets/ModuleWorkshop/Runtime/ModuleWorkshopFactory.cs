using UnityEngine;

// The original three geometries, bottom-centred roots and connector definitions.
public sealed class ModuleWorkshopFactory : MonoBehaviour
{
    public Transform ModulesRoot;
    public Material BodyMaterial;
    public ModuleWorkshopController Controller;
    public void ResetModules()
    {
        Controller.Select(null); Controller.History.Clear();
        for (int i = ModulesRoot.childCount - 1; i >= 0; i--)
        {
            var obj = ModulesRoot.GetChild(i).gameObject; obj.SetActive(false);
            if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }
        CreateBox("Cube", new Vector3(-.2f, 0, 0), Vector3.one * .1f, new Color(.75f, .45f, .35f));
        CreateBox("Cuboid", Vector3.zero, new Vector3(.2f, .1f, .1f), new Color(.4f, .65f, .85f));
        CreateCylinder(new Vector3(.25f, 0, 0));
    }
    public BuildModule CreateBox(string label, Vector3 position, Vector3 size, Color color)
    {
        var module = CreateRoot(label, position, color, PrimitiveType.Cube, size, size.y);
        AddConnector(module, ConnectorKind.TopBottom, new Vector3(0, size.y, 0), Vector3.up, new Vector2(size.x, size.z));
        AddConnector(module, ConnectorKind.TopBottom, Vector3.zero, Vector3.down, new Vector2(size.x, size.z));
        AddConnector(module, ConnectorKind.Side, new Vector3(0, size.y / 2, size.z / 2), Vector3.forward, new Vector2(size.x, size.y));
        AddConnector(module, ConnectorKind.Side, new Vector3(0, size.y / 2, -size.z / 2), Vector3.back, new Vector2(size.x, size.y));
        AddConnector(module, ConnectorKind.Side, new Vector3(size.x / 2, size.y / 2, 0), Vector3.right, new Vector2(size.z, size.y));
        AddConnector(module, ConnectorKind.Side, new Vector3(-size.x / 2, size.y / 2, 0), Vector3.left, new Vector2(size.z, size.y));
        module.RefreshConnectors(); return module;
    }
    public BuildModule CreateCylinder(Vector3 position)
    {
        var module = CreateRoot("Cylinder", position, new Color(.55f, .8f, .5f), PrimitiveType.Cylinder, new Vector3(.1f, .05f, .1f), .1f);
        AddConnector(module, ConnectorKind.TopBottom, new Vector3(0, .1f, 0), Vector3.up, Vector2.one * .1f);
        AddConnector(module, ConnectorKind.TopBottom, Vector3.zero, Vector3.down, Vector2.one * .1f);
        module.RefreshConnectors(); return module;
    }
    private BuildModule CreateRoot(string label, Vector3 position, Color color, PrimitiveType type, Vector3 scale, float height)
    {
        var root = new GameObject("Module_" + label); root.transform.SetParent(ModulesRoot, false); root.transform.position = position;
        var body = GameObject.CreatePrimitive(type); body.name = "Body";
        body.transform.SetParent(root.transform, false); body.transform.localScale = scale;
        body.transform.localPosition = Vector3.up * height * .5f;
        body.GetComponent<Renderer>().sharedMaterial = BodyMaterial;
        var module = root.AddComponent<BuildModule>(); module.BaseColor = color; module.RefreshColor(false); return module;
    }
    private static void AddConnector(BuildModule owner, ConnectorKind kind, Vector3 position, Vector3 normal, Vector2 size)
    {
        var obj = new GameObject("Connector_" + kind); obj.transform.SetParent(owner.transform, false);
        obj.transform.localPosition = position;
        obj.transform.localRotation = Quaternion.LookRotation(normal, Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > .99f ? Vector3.forward : Vector3.up);
        var connector = obj.AddComponent<BuildConnector>(); connector.kind = kind; connector.faceSize = size;
    }
}
