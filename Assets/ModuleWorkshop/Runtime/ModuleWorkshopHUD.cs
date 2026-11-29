using UnityEngine;

public sealed class ModuleWorkshopHUD : MonoBehaviour
{
    public ModuleWorkshopController Controller;
    public ModuleWorkshopFactory Factory;
    public Font UIFont;
    private GUIStyle label, button;
    public static bool ContainsPointer(Vector2 screen) => new Rect(12, 12, Mathf.Min(Screen.width - 24, 930), 170)
        .Contains(new Vector2(screen.x, Screen.height - screen.y));
    private void OnGUI()
    {
        if (label == null)
        {
            label = new GUIStyle(GUI.skin.label) { font = UIFont, fontSize = 18, wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { font = UIFont, fontSize = 17 };
        }
        float width = Mathf.Min(Screen.width - 24, 930);
        GUI.Box(new Rect(12, 12, width, 170), GUIContent.none);
        string selected = Controller.Selected ? Controller.Selected.name + "  " + Controller.Selected.transform.position.ToString("F2") : "无选择";
        GUI.Label(new Rect(24, 20, width - 24, 125),
            "独立模块编辑器 · 1 cm 网格 · 不使用相机图像或 MediaPipe\n" +
            "左键选择/水平拖动；Shift+拖动切换视平面自由移动；中键转视角\n" +
            "E/Q 升降；A/I 缩放；S 旋转90°；M 撤销；滚轮5格升降1cm，无选择时缩放视图\n" +
            $"当前：{selected}　撤销记录：{Controller.History.Count}/50", label);
        if (GUI.Button(new Rect(24, 144, 200, 28), "重置三种模块", button)) Factory.ResetModules();
        if (GUI.Button(new Rect(235, 144, 130, 28), "撤销 (M)", button)) Controller.Undo();
    }
}
