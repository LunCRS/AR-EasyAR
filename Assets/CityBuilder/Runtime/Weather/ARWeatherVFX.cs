using UnityEngine;

/// <summary>
/// AR weather VFX. Ground tilt from gyro gravity; particles fall along gravity
/// in world space so the AR camera gives natural perspective (far = smaller).
/// Rain = thin streaks; snow = soft flakes; thunder = occasional cartoon flash.
/// </summary>
public class ARWeatherVFX : MonoBehaviour
{
    [SerializeField] Camera arCamera;
    [SerializeField] float floorOffsetMeters = 1.2f;
    [SerializeField] float followDistance = 1.15f;
    [SerializeField] float areaWidth = 2.8f;
    [SerializeField] float areaDepth = 3.5f;
    [SerializeField] float fallHeight = 2.2f;
    [SerializeField] bool useGyroGround = true;
    [SerializeField] [Range(0.4f, 2f)] float intensity = 1f;
    [Tooltip("雷暴：每隔多少秒掷一次骰子")]
    [SerializeField] float thunderIntervalSeconds = 10f;
    [Tooltip("每次掷骰出现闪电的概率")]
    [SerializeField] [Range(0f, 1f)] float thunderChance = 0.3f;
    [Tooltip("屏幕角标，确认特效脚本在跑")]
    [SerializeField] bool showHudHint;

    WeatherKind _kind = WeatherKind.Unknown;
    Transform _root;
    ParticleSystem _precip;
    ParticleSystem _flake;
    ParticleSystem _mist;
    Material _rainMat;
    Material _flakeMat;
    Texture2D _streakTex;
    Texture2D _softTex;
    Texture2D _whiteTex;
    Mesh _rainMesh;

    bool _hasCustomGround;
    Vector3 _groundPoint;
    Vector3 _groundNormal = Vector3.up;
    Vector3 _up = Vector3.up;
    string _hint = "天气特效: 关";

    // Cartoon lightning
    float _nextThunderRoll = -1f;
    float _flashUntil;
    float _flashPeak;
    Color _flashColor = Color.clear;
    bool _boltVisible;
    float _boltUntil;
    readonly Vector2[] _boltPts = new Vector2[7];

    public WeatherKind Kind => _kind;
    public void BindCamera(Camera camera) { arCamera = camera; }

    void Awake()
    {
        if (SystemInfo.supportsGyroscope)
        {
            Input.gyro.enabled = true;
            Input.gyro.updateInterval = 1f / 60f;
        }

        ResolveCamera();
        EnsureSystems();
        ApplyKind(WeatherKind.Unknown, force: true);
        Debug.Log("[ARWeatherVFX] Awake ok, gyro=" + SystemInfo.supportsGyroscope);
    }

    void OnDestroy()
    {
        if (_rainMat != null) Destroy(_rainMat);
        if (_flakeMat != null) Destroy(_flakeMat);
        if (_streakTex != null) Destroy(_streakTex);
        if (_softTex != null) Destroy(_softTex);
        if (_whiteTex != null) Destroy(_whiteTex);
        if (_rainMesh != null) Destroy(_rainMesh);
        if (_root != null) Destroy(_root.gameObject);
    }

    void LateUpdate()
    {
        ResolveCamera();
        if (arCamera == null || _root == null) return;
        UpdateAnchor();
        TickThunder();
    }

    void TickThunder()
    {
        if (_kind != WeatherKind.Thunder) return;

        if (_nextThunderRoll < 0f)
            _nextThunderRoll = Time.unscaledTime + thunderIntervalSeconds;

        if (Time.unscaledTime >= _nextThunderRoll)
        {
            _nextThunderRoll = Time.unscaledTime + Mathf.Max(3f, thunderIntervalSeconds);
            if (Random.value < thunderChance)
                TriggerCartoonLightning();
        }
    }

    void TriggerCartoonLightning()
    {
        // Soft full-screen wash (cartoon, not photoreal).
        _flashPeak = Time.unscaledTime;
        _flashUntil = Time.unscaledTime + 0.45f;
        _flashColor = new Color(0.75f, 0.88f, 1f, 0.55f);

        // Zigzag bolt in screen space.
        float x = Random.Range(Screen.width * 0.2f, Screen.width * 0.8f);
        float y = Screen.height * 0.04f;
        _boltPts[0] = new Vector2(x, y);
        for (int i = 1; i < _boltPts.Length; i++)
        {
            x += Random.Range(-Screen.width * 0.08f, Screen.width * 0.08f);
            y += Screen.height * Random.Range(0.09f, 0.13f);
            _boltPts[i] = new Vector2(Mathf.Clamp(x, 20f, Screen.width - 20f), y);
        }

        _boltVisible = true;
        _boltUntil = Time.unscaledTime + 0.28f;
        Debug.Log("[ARWeatherVFX] Cartoon lightning");
    }

    void OnGUI()
    {
        if (Event.current == null || Event.current.type != EventType.Repaint) return;
        EnsureWhiteTex();

        if (_kind == WeatherKind.Thunder && Time.unscaledTime < _flashUntil)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _flashPeak) / 0.45f);
            // Cartoon double-pulse: bright → dim → kick → fade.
            float pulse = t < 0.15f ? 1f
                : t < 0.3f ? 0.2f
                : t < 0.45f ? 0.85f
                : Mathf.Lerp(0.85f, 0f, (t - 0.45f) / 0.55f);
            var c = GUI.color;
            GUI.color = new Color(_flashColor.r, _flashColor.g, _flashColor.b, _flashColor.a * pulse);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _whiteTex);
            GUI.color = c;
        }

        if (_boltVisible && Time.unscaledTime < _boltUntil)
            DrawCartoonBolt();
        else
            _boltVisible = false;

        if (!showHudHint) return;
        var style = new GUIStyle(GUI.skin.box)
        {
            fontSize = 22,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = Color.white }
        };
        GUI.Box(new Rect(12, 120, 420, 48), _hint, style);
    }

    void DrawCartoonBolt()
    {
        // Avoid GUIUtility.RotateAroundPivot — unreliable on some Android builds.
        // Stamp overlapping squares along each segment (reads as a thick zigzag).
        float alpha = Mathf.Clamp01((_boltUntil - Time.unscaledTime) / 0.28f);
        var old = GUI.color;
        for (int pass = 0; pass < 2; pass++)
        {
            float thickness = pass == 0 ? 18f : 7f;
            GUI.color = pass == 0
                ? new Color(0.45f, 0.7f, 1f, 0.45f * alpha)
                : new Color(1f, 1f, 1f, 0.95f * alpha);

            for (int i = 0; i < _boltPts.Length - 1; i++)
                DrawDottedSegment(_boltPts[i], _boltPts[i + 1], thickness);
        }
        GUI.color = old;
    }

    void DrawDottedSegment(Vector2 a, Vector2 b, float thickness)
    {
        float len = Vector2.Distance(a, b);
        int steps = Mathf.Max(2, Mathf.CeilToInt(len / (thickness * 0.45f)));
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector2 p = Vector2.Lerp(a, b, t);
            GUI.DrawTexture(
                new Rect(p.x - thickness * 0.5f, p.y - thickness * 0.5f, thickness, thickness),
                _whiteTex);
        }
    }

    void EnsureWhiteTex()
    {
        if (_whiteTex != null) return;
        _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        _whiteTex.SetPixel(0, 0, Color.white);
        _whiteTex.Apply(false, true);
    }

    public void SetGroundPlane(Vector3 point, Vector3 normal)
    {
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        _groundPoint = point;
        _groundNormal = normal.normalized;
        _hasCustomGround = true;
    }

    public void ClearGroundPlane()
    {
        _hasCustomGround = false;
    }

    public void SetWeather(WeatherKind kind)
    {
        ApplyKind(kind, force: true);
        _hint = "天气特效: " + kind;
        Debug.Log("[ARWeatherVFX] SetWeather " + kind + " cam=" + (arCamera != null) + " up=" + _up);
    }

    void ResolveCamera()
    {
        if (arCamera != null) return;
        arCamera = Camera.main;
        if (arCamera != null) return;
        if (arCamera == null) arCamera = FindObjectOfType<Camera>();
    }

    Vector3 EstimateUp()
    {
        if (_hasCustomGround) return _groundNormal.normalized;

        if (Physics.gravity.sqrMagnitude > 1e-6f)
        {
            Vector3 physUp = (-Physics.gravity).normalized;
            if (useGyroGround && SystemInfo.supportsGyroscope && Input.gyro.enabled && arCamera != null)
            {
                Vector3 g = Input.gyro.gravity;
                if (g.sqrMagnitude > 0.1f)
                {
                    Vector3 worldG = arCamera.transform.TransformDirection(g);
                    if (worldG.sqrMagnitude > 0.1f)
                        return Vector3.Slerp(physUp, (-worldG).normalized, 0.35f).normalized;
                }
            }
            return physUp;
        }
        return Vector3.up;
    }

    void UpdateAnchor()
    {
        if (!arCamera || !_root) return;
        _up = EstimateUp();
        Vector3 cam = arCamera.transform.position;

        Vector3 forward = Vector3.ProjectOnPlane(arCamera.transform.forward, _up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.ProjectOnPlane(arCamera.transform.right, _up);
        if (forward.sqrMagnitude < 1e-4f)
            forward = Vector3.forward;
        forward.Normalize();

        Vector3 onPlane;
        if (_hasCustomGround)
        {
            var plane = new Plane(_up, _groundPoint);
            onPlane = cam - _up * plane.GetDistanceToPoint(cam);
        }
        else
        {
            onPlane = cam - _up * Mathf.Max(0.5f, floorOffsetMeters);
        }

        _root.position = onPlane + forward * followDistance;
        _root.rotation = Quaternion.LookRotation(forward, _up);
    }

    void EnsureSystems()
    {
        if (_root != null) return;

        var go = new GameObject("WeatherVFXRoot");
        go.transform.SetParent(transform, false);
        _root = go.transform;

        _softTex = MakeSoftDisk(64);
        _streakTex = MakeStreakTex(8, 48);
        _rainMat = MakeMat(_streakTex);
        _flakeMat = MakeMat(_softTex);
        _rainMesh = MakeRainStreakMesh();

        _precip = CreatePs("Rain", _root);
        _flake = CreatePs("Snow", _root);
        _mist = CreatePs("Mist", _root);

        SetMat(_precip, _rainMat);
        SetMat(_flake, _flakeMat);
        SetMat(_mist, _flakeMat);
    }

    /// <summary>Tall thin quad (fallback mesh path).</summary>
    static Mesh MakeRainStreakMesh()
    {
        var mesh = new Mesh { name = "RainStreak" };
        const float w = 0.06f;
        const float h = 0.5f;
        mesh.vertices = new[]
        {
            new Vector3(-w, -h, 0f),
            new Vector3(w, -h, 0f),
            new Vector3(w, h, 0f),
            new Vector3(-w, h, 0f),
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f),
        };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
        return mesh;
    }

    static ParticleSystem CreatePs(string name, Transform parent)
    {
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        var ps = child.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;

        var emission = ps.emission;
        emission.rateOverTime = 0f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;

        var r = child.GetComponent<ParticleSystemRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.minParticleSize = 0.002f;
        r.maxParticleSize = 0.45f;
        return ps;
    }

    static void SetMat(ParticleSystem ps, Material mat)
    {
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
    }

    static Material MakeMat(Texture2D tex)
    {
        var bundled = Resources.Load<Material>("JHYXWeather/WeatherParticles");
        if (bundled)
        {
            var copy = new Material(bundled);
            if (tex) copy.mainTexture = tex;
            return copy;
        }
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("UI/Default");
        if (shader == null) shader = Shader.Find("Mobile/Particles/Alpha Blended");
        if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null)
        {
            var builtin = Resources.GetBuiltinResource<Material>("Default-Particle.mat");
            if (builtin != null)
            {
                var copy = new Material(builtin);
                if (tex != null) copy.mainTexture = tex;
                return copy;
            }
            shader = Shader.Find("Hidden/InternalErrorShader");
        }

        var mat = new Material(shader);
        if (tex != null) mat.mainTexture = tex;
        if (mat.HasProperty("_Color")) mat.color = Color.white;
        return mat;
    }

    void ApplyKind(WeatherKind kind, bool force)
    {
        if (!force && kind == _kind) return;
        _kind = kind;
        EnsureSystems();
        ResolveCamera();
        UpdateAnchor();

        StopAll();
        _boltVisible = false;
        if (kind == WeatherKind.Thunder)
        {
            // Immediate bolt so QA can confirm lightning without waiting 10s.
            TriggerCartoonLightning();
            _nextThunderRoll = Time.unscaledTime + thunderIntervalSeconds;
        }
        else
        {
            _nextThunderRoll = -1f;
        }

        float k = Mathf.Max(0.5f, intensity);

        switch (kind)
        {
            case WeatherKind.Clear:
                SetupMist(new Color(1f, 0.92f, 0.6f, 0.25f), 6f * k, 0.04f);
                break;
            case WeatherKind.Cloudy:
                SetupMist(new Color(0.9f, 0.92f, 0.95f, 0.3f), 8f * k, 0.55f);
                break;
            case WeatherKind.Overcast:
                SetupMist(new Color(0.55f, 0.58f, 0.62f, 0.36f), 11f * k, 0.7f);
                break;
            case WeatherKind.Fog:
                // More present fog / haze veil.
                SetupMist(new Color(0.9f, 0.93f, 0.96f, 0.55f), 22f * k, 1.25f);
                break;
            case WeatherKind.Haze:
                SetupMist(new Color(0.82f, 0.74f, 0.55f, 0.45f), 16f * k, 1.0f);
                break;
            case WeatherKind.LightRain:
                SetupRain(55f * k, 3.8f, 0.022f, 0.2f, new Color(0.75f, 0.88f, 1f, 0.7f));
                break;
            case WeatherKind.Rain:
                SetupRain(80f * k, 4.2f, 0.026f, 0.24f, new Color(0.7f, 0.85f, 1f, 0.75f));
                break;
            case WeatherKind.HeavyRain:
                SetupRain(110f * k, 4.8f, 0.03f, 0.28f, new Color(0.68f, 0.82f, 1f, 0.8f));
                break;
            case WeatherKind.Thunder:
                SetupRain(95f * k, 4.5f, 0.028f, 0.26f, new Color(0.72f, 0.84f, 1f, 0.75f));
                break;
            case WeatherKind.Sleet:
                SetupRain(48f * k, 3.6f, 0.022f, 0.2f, new Color(0.85f, 0.9f, 1f, 0.65f));
                SetupSnow(18f * k, 0.75f, 0.045f, new Color(1f, 1f, 1f, 0.7f));
                break;
            case WeatherKind.LightSnow:
                SetupSnow(26f * k, 0.55f, 0.05f, new Color(1f, 1f, 1f, 0.7f));
                break;
            case WeatherKind.Snow:
                SetupSnow(42f * k, 0.7f, 0.06f, new Color(1f, 1f, 1f, 0.78f));
                break;
            case WeatherKind.HeavySnow:
                SetupSnow(64f * k, 0.9f, 0.075f, new Color(1f, 1f, 1f, 0.85f));
                break;
            default:
                _hint = "天气特效: 关";
                break;
        }
    }

    void StopAll()
    {
        StopOne(_precip);
        StopOne(_flake);
        StopOne(_mist);
    }

    static void StopOne(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var e = ps.emission;
        e.rateOverTime = 0f;
        var v = ps.velocityOverLifetime;
        v.enabled = false;
        var n = ps.noise;
        n.enabled = false;
        var c = ps.colorOverLifetime;
        c.enabled = false;
        var r = ps.rotationOverLifetime;
        r.enabled = false;
        var main = ps.main;
        main.startSize3D = false;
        main.gravityModifier = 0f;
        var sizeLife = ps.sizeOverLifetime;
        sizeLife.enabled = false;
        var trails = ps.trails;
        trails.enabled = false;
        var rend = ps.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.alignment = ParticleSystemRenderSpace.View;
            rend.mesh = null;
        }
    }

    /// <summary>
    /// Thin vertical rain lines.
    /// Spawn throughout a tall volume so rain is visible from top to bottom of the view
    /// (not only the upper band). Keep alpha/size steady while falling so lower screen stays readable.
    /// </summary>
    void SetupRain(float rate, float speed, float thickness, float length, Color color)
    {
        var main = _precip.main;
        // Slightly longer life so drops remain visible as they cross the lower FOV.
        main.startLifetime = (fallHeight / Mathf.Max(0.5f, speed)) * 1.15f;
        main.startSpeed = 0f;
        main.startSize3D = true;
        main.startSizeX = Mathf.Max(0.018f, thickness);
        main.startSizeY = Mathf.Max(0.16f, length);
        main.startSizeZ = main.startSizeX;
        main.maxParticles = 420;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _precip.emission;
        emission.rateOverTime = rate;

        // Tall emission column: rain appears across the whole vertical FOV, not only near the top.
        var shape = _precip.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaWidth * 1.05f, fallHeight * 0.85f, areaDepth);
        shape.position = new Vector3(0f, fallHeight * 0.55f, -0.15f); // a bit toward camera

        var vol = _precip.velocityOverLifetime;
        vol.enabled = true;
        vol.space = ParticleSystemSimulationSpace.Local;
        vol.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        vol.y = -speed;
        vol.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);

        // Stay opaque most of the fall; only soft-kill at the very end.
        var col = _precip.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
            new[]
            {
                new GradientAlphaKey(color.a * 0.85f, 0f),
                new GradientAlphaKey(color.a, 0.1f),
                new GradientAlphaKey(color.a, 0.9f),
                new GradientAlphaKey(color.a * 0.35f, 1f)
            });
        col.color = g;

        // Grow a bit over lifetime to offset perspective thinning toward the ground / lower FOV.
        var sizeLife = _precip.sizeOverLifetime;
        sizeLife.enabled = true;
        sizeLife.separateAxes = false;
        sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 1.35f));

        var trails = _precip.trails;
        trails.enabled = false;

        var rend = _precip.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.VerticalBillboard;
        rend.alignment = ParticleSystemRenderSpace.View;
        rend.mesh = null;
        rend.sharedMaterial = _rainMat;
        rend.lengthScale = 1f;
        rend.velocityScale = 0f;
        rend.minParticleSize = 0.004f;
        rend.maxParticleSize = 0.55f;

        _precip.Play();
        _precip.Emit(Mathf.Clamp(Mathf.RoundToInt(rate * 0.35f), 16, 60));
    }

    void SetupSnow(float rate, float speed, float size, Color color)
    {
        var main = _flake.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6f);
        main.startSpeed = 0f;
        main.startSize3D = false;
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
        main.maxParticles = 260;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

        var emission = _flake.emission;
        emission.rateOverTime = rate;

        var shape = _flake.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaWidth, 0.12f, areaDepth);
        shape.position = new Vector3(0f, fallHeight, 0f);

        var vol = _flake.velocityOverLifetime;
        vol.enabled = true;
        vol.space = ParticleSystemSimulationSpace.Local;
        vol.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        vol.y = -speed;
        vol.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);

        var noise = _flake.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 0.3f;
        noise.scrollSpeed = 0.2f;
        noise.octaveCount = 2;

        var rot = _flake.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

        var col = _flake.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(color.a, 0.2f),
                new GradientAlphaKey(color.a, 0.8f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = g;

        var rend = _flake.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = _flakeMat;
        rend.velocityScale = 0f;
        rend.lengthScale = 1f;
        rend.maxParticleSize = 0.3f;

        _flake.Play();
        _flake.Emit(Mathf.Clamp(Mathf.RoundToInt(rate * 0.3f), 10, 50));
    }

    void SetupMist(Color color, float rate, float size)
    {
        var main = _mist.main;
        main.startLifetime = 5.5f;
        main.startSpeed = 0.03f;
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.7f, size);
        main.maxParticles = 70;
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = _mist.emission;
        emission.rateOverTime = rate;

        var shape = _mist.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaWidth, fallHeight * 0.75f, areaDepth);
        shape.position = new Vector3(0f, fallHeight * 0.35f, 0f);

        var col = _mist.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(color.a, 0.4f),
                new GradientAlphaKey(color.a * 0.85f, 0.7f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = g;

        var rend = _mist.GetComponent<ParticleSystemRenderer>();
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sharedMaterial = _flakeMat;
        rend.maxParticleSize = 0.55f;

        _mist.Play();
        _mist.Emit(Mathf.Clamp(Mathf.RoundToInt(rate * 0.4f), 10, 28));
    }

    static Texture2D MakeSoftDisk(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        float r = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - r) / r;
            float dy = (y - r) / r;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - d);
            a *= a;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply(false, false);
        return tex;
    }

    static Texture2D MakeStreakTex(int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        float cx = (w - 1) * 0.5f;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float nx = Mathf.Abs(x - cx) / Mathf.Max(0.5f, cx);
            float ny = y / (float)Mathf.Max(1, h - 1);
            float edge = Mathf.Clamp01(1f - nx * nx * 10f);
            float tip = Mathf.Clamp01(1f - Mathf.Abs(ny - 0.5f) * 1.7f);
            float a = edge * tip * 0.9f;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        tex.Apply(false, false);
        return tex;
    }
}
