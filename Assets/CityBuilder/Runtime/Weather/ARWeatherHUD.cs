using System;
using System.Collections;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Bottom-right weather text (晴 / 多云 / 小雨 / 中雨 …).
/// Prefers near-realtime 实况; falls back to today's day/night forecast.
/// Debug strip sits above the "召唤建筑" button.
/// </summary>
[DefaultExecutionOrder(80)]
public class ARWeatherHUD : MonoBehaviour
{
    struct Station
    {
        public string CmaId;
        public string WeatherCnId; // 中国天气网城市码，用于实况
        public double Lat;
        public double Lon;
        public Station(string cmaId, string weatherCnId, double lat, double lon)
        {
            CmaId = cmaId;
            WeatherCnId = weatherCnId;
            Lat = lat;
            Lon = lon;
        }
    }

    [SerializeField] float refreshIntervalSeconds = 600f;
    [SerializeField] float locationTimeoutSeconds = 12f;
    [Tooltip("等 AR/摄像头权限稳定后再拉天气，避免定位弹窗挡住识别")]
    [SerializeField] float startDelaySeconds = 0f;
    [Tooltip("关闭后只用备用坐标，不弹定位权限（更稳）；打开后更接近手机天气所在城市")]
    [SerializeField] bool requestGps = true;
    [SerializeField] int fontSize = 28;
    [Tooltip("距屏幕右边的间距")]
    [SerializeField] float marginRight = 24f;
    [Tooltip("显示底部天气调试按钮")]
    [SerializeField] bool showDebugBar;
    [Tooltip("Editor / GPS 失败时的备用坐标（默认北京）")]
    [SerializeField] double fallbackLatitude = 39.9042;
    [SerializeField] double fallbackLongitude = 116.4074;
    [SerializeField] bool useFallbackWhenGpsFails = true;
    [SerializeField] ARWeatherVFX weatherVfx;

    // Major CN cities → CMA station + weather.com.cn city id.
    static readonly Station[] CmaStations =
    {
        new Station("54511", "101010100", 39.81, 116.47), // 北京
        new Station("54517_tj", "101030100", 39.07, 117.21), // 天津
        new Station("58367", "101020100", 31.19, 121.43), // 上海
        new Station("58370", "101020600", 31.22, 121.55), // 浦东
        new Station("57516", "101040100", 29.58, 106.47), // 重庆
        new Station("50953", "101050101", 45.93, 126.58), // 哈尔滨
        new Station("54161", "101060101", 43.89, 125.23), // 长春
        new Station("54342", "101070101", 41.73, 123.51), // 沈阳
        new Station("54662", "101070201", 38.91, 121.64), // 大连
        new Station("53466", "101080101", 40.76, 111.71), // 呼和浩特
        new Station("53698-sjz", "101090101", 38.0167, 114.4), // 石家庄
        new Station("51463", "101130101", 43.79, 87.65), // 乌鲁木齐
        new Station("52889", "101160101", 36.04, 103.88), // 兰州
        new Station("52866", "101150101", 36.66, 101.73), // 西宁
        new Station("V8870", "101110101", 34.31, 108.94), // 西安
        new Station("53614", "101170101", 38.47, 106.21), // 银川
        new Station("57083", "101180101", 34.71, 113.66), // 郑州
        new Station("54823", "101120101", 36.60, 117.01), // 济南
        new Station("54857", "101120201", 36.07, 120.33), // 青岛
        new Station("53679", "101100101", 37.75, 112.54), // 太原
        new Station("58321", "101220101", 31.96, 117.06), // 合肥
        new Station("57494", "101200101", 30.60, 114.05), // 武汉
        new Station("57687", "101250101", 28.20, 112.98), // 长沙
        new Station("58238", "101190101", 31.93, 118.90), // 南京
        new Station("58349", "101190401", 31.41, 120.56), // 苏州
        new Station("58354", "101190201", 31.61, 120.35), // 无锡
        new Station("S1003", "101270101", 30.59, 104.16), // 成都
        new Station("57816", "101260101", 26.59, 106.73), // 贵阳
        new Station("56778", "101290101", 25.01, 102.65), // 昆明
        new Station("59431", "101300101", 22.78, 108.55), // 南宁
        new Station("57957", "101300501", 25.32, 110.30), // 桂林
        new Station("55591", "101140101", 29.66, 91.14), // 拉萨
        new Station("58457", "101210101", 30.23, 120.16), // 杭州
        new Station("58562", "101210401", 29.80, 121.50), // 宁波
        new Station("58659", "101210701", 28.03, 120.66), // 温州
        new Station("58549", "101210901", 29.11, 119.66), // 金华
        new Station("58606", "101240101", 28.59, 115.90), // 南昌
        new Station("59287", "101280101", 23.21, 113.48), // 广州
        new Station("59493", "101280601", 22.54, 114.00), // 深圳
        new Station("59289", "101281601", 22.97, 113.74), // 东莞
        new Station("59485", "101281701", 22.49, 113.38), // 中山
        new Station("59488", "101280701", 22.28, 113.57), // 珠海
        new Station("58847", "101230101", 26.08, 119.29), // 福州
        new Station("59134", "101230201", 24.49, 118.08), // 厦门
        new Station("59758", "101310101", 19.99, 110.25), // 海口
        new Station("M1068", "101310201", 18.25, 109.51), // 三亚
        new Station("58968", "101340101", 25.03, 121.53), // 台北
        new Station("45011B", "101330101", 22.16, 113.57), // 澳门
    };

    static readonly (WeatherKind kind, string label)[] DebugChoices =
    {
        (WeatherKind.Clear, "晴"),
        (WeatherKind.Cloudy, "多云"),
        (WeatherKind.Overcast, "阴"),
        (WeatherKind.Fog, "雾"),
        (WeatherKind.LightRain, "小雨"),
        (WeatherKind.Rain, "中雨"),
        (WeatherKind.HeavyRain, "大雨"),
        (WeatherKind.Thunder, "雷"),
        (WeatherKind.LightSnow, "小雪"),
        (WeatherKind.Snow, "中雪"),
        (WeatherKind.HeavySnow, "大雪"),
        (WeatherKind.Sleet, "雨雪"),
    };

    string _weatherText = "天气…";
    WeatherKind _kind = WeatherKind.Unknown;
    bool _debugLocked;
    GUIStyle _style;
    GUIStyle _btnStyle;
    GUIStyle _btnActiveStyle;
    Texture2D _bg;
    Coroutine _loop;
    Coroutine _manualFetch;
    string _lastLiveText;
    WeatherKind _lastLiveKind;
    public string LocationText { get; private set; } = "默认北京";
    public bool Refreshing { get; private set; }

    public string WeatherText => _weatherText;
    public WeatherKind Kind => _kind;
    public bool DebugLocked => _debugLocked;
    /// <summary>Fired when display text / kind changes (kind, text).</summary>
    public event Action<WeatherKind, string> WeatherChanged;

    void Awake()
    {
        EnsureVfx();
    }

    void OnEnable()
    {
        EnsureVfx();
        if (_loop == null)
            _loop = StartCoroutine(RefreshLoop());
    }

    void OnDisable()
    {
        if (_loop != null)
        {
            StopCoroutine(_loop);
            _loop = null;
        }
        if (_manualFetch != null)
        {
            StopCoroutine(_manualFetch);
            _manualFetch = null;
        }

        if (Input.location.isEnabledByUser && Input.location.status != LocationServiceStatus.Stopped)
            Input.location.Stop();
    }

    // Leave room above BuildingSummoner's bottom "召唤建筑" button (y = Screen.height-180, h=110).
    const float SummonButtonReserve = 200f;

    void OnGUI()
    {
        if (!showDebugBar || Event.current == null) return;
        EnsureStyle();

        // Always process IMGUI like BuildingSummoner — do not filter events away,
        // otherwise Android touch often never hits GUI.Button.
        float barTop = 0f;
        if (showDebugBar)
            barTop = DrawDebugBar();

        var et = Event.current.type;
        if (et != EventType.Repaint && et != EventType.Layout) return;

        string label = _weatherText;
        if (_debugLocked) label = label + " ·调试";

        var content = new GUIContent(label);
        var size = _style.CalcSize(content);
        float padX = 18f;
        float padY = 10f;
        float boxW = size.x + padX * 2f;
        float boxH = size.y + padY * 2f;
        float x = Screen.width - boxW - Mathf.Max(12f, marginRight);
        // Sit just above the weather debug strip (or summon button if strip hidden).
        float y = (showDebugBar ? barTop : Screen.height - SummonButtonReserve) - boxH - 8f;
        if (y < 8f) y = 8f;
        var rect = new Rect(x, y, boxW, boxH);

        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(rect, _bg);
        GUI.color = old;
        GUI.Label(new Rect(rect.x + padX, rect.y + padY, size.x, size.y), content, _style);
    }

    /// <returns>Top Y of the debug bar (so weather label can sit above it).</returns>
    float DrawDebugBar()
    {
        const float pad = 8f;
        const float titleH = 28f;
        const float btnH = 52f;
        const float gap = 6f;
        float btnW = Mathf.Clamp((Screen.width - pad * 2f - gap * 5f) / 6f, 64f, 120f);
        int cols = 6;
        int rows = (DebugChoices.Length + cols - 1) / cols;
        float barH = pad + titleH + rows * (btnH + gap) + (btnH + gap) + pad; // +1 row for 回实况
        // Place ABOVE the summon button so it is visible and clickable.
        float barY = Screen.height - SummonButtonReserve - barH;
        if (barY < 60f) barY = 60f;
        var bar = new Rect(pad, barY, Screen.width - pad * 2f, barH);

        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.62f);
        GUI.DrawTexture(bar, _bg);
        GUI.color = old;

        GUI.Label(new Rect(bar.x + pad, bar.y + 4f, bar.width - pad * 2f, titleH),
            "点这里切换天气（调试）",
            new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1f, 0.95f, 0.55f) }
            });

        float row0Y = bar.y + pad + titleH;

        // Unlock / resume live weather
        var liveRect = new Rect(bar.x + pad, row0Y, btnW + 36f, btnH);
        var liveStyle = _debugLocked ? _btnStyle : _btnActiveStyle;
        if (GUI.Button(liveRect, _debugLocked ? "回实况" : "实况中", liveStyle))
            _debugLocked = false;

        for (int i = 0; i < DebugChoices.Length; i++)
        {
            int row = i / cols;
            int col = i % cols;
            float bx = bar.x + pad + col * (btnW + gap);
            float by = row0Y + (row + 1) * (btnH + gap);
            var r = new Rect(bx, by, btnW, btnH);
            bool active = _debugLocked && _kind == DebugChoices[i].kind;
            if (GUI.Button(r, DebugChoices[i].label, active ? _btnActiveStyle : _btnStyle))
                ForceWeather(DebugChoices[i].kind, DebugChoices[i].label);
        }

        return bar.y;
    }

    /// <summary>Debug / QA: lock weather text + VFX until "回实况".</summary>
    public void ForceWeather(WeatherKind kind, string label = null)
    {
        _debugLocked = true;
        if (string.IsNullOrEmpty(label))
            label = KindToLabel(kind);
        SetWeatherDisplay(label, kind, force: true);
    }

    public void RefreshUsingDeviceLocation()
    {
        requestGps = true;
        _debugLocked = false;
        StartManualFetch(true);
    }

    public void ClearDebugOverride()
    {
        _debugLocked = false;
        if (!string.IsNullOrEmpty(_lastLiveText)) SetWeatherDisplay(_lastLiveText, _lastLiveKind, true);
        StartManualFetch(requestGps);
    }

    void StartManualFetch(bool allowGps)
    {
        // A manual request owns the refresh cycle; do not leave a default-city request racing it.
        if (_loop != null) { StopCoroutine(_loop); _loop = null; }
        if (_manualFetch != null)
            StopCoroutine(_manualFetch);
        _manualFetch = StartCoroutine(ManualFetch(allowGps));
    }

    IEnumerator ManualFetch(bool allowGps)
    {
        yield return FetchOnce(allowGps);
        _manualFetch = null;
        if (isActiveAndEnabled) _loop = StartCoroutine(PeriodicRefresh());
    }

    public static string KindToLabel(WeatherKind kind)
    {
        switch (kind)
        {
            case WeatherKind.Clear: return "晴";
            case WeatherKind.Cloudy: return "多云";
            case WeatherKind.Overcast: return "阴";
            case WeatherKind.Fog: return "雾";
            case WeatherKind.Haze: return "霾";
            case WeatherKind.LightRain: return "小雨";
            case WeatherKind.Rain: return "中雨";
            case WeatherKind.HeavyRain: return "大雨";
            case WeatherKind.Thunder: return "雷阵雨";
            case WeatherKind.Sleet: return "雨夹雪";
            case WeatherKind.LightSnow: return "小雪";
            case WeatherKind.Snow: return "中雪";
            case WeatherKind.HeavySnow: return "大雪";
            default: return "未知";
        }
    }

    void EnsureVfx()
    {
        if (weatherVfx == null)
            weatherVfx = FindObjectOfType<ARWeatherVFX>();
        if (weatherVfx == null)
            weatherVfx = gameObject.AddComponent<ARWeatherVFX>();
    }

    void EnsureStyle()
    {
        if (_bg == null)
        {
            _bg = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _bg.SetPixel(0, 0, Color.white);
            _bg.Apply(false, true);
        }

        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight,
                normal = { textColor = Color.white }
            };
        }
        else _style.fontSize = fontSize;

        if (_btnStyle == null)
        {
            _btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 26,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white },
                hover = { textColor = Color.white },
                active = { textColor = Color.white }
            };
        }

        if (_btnActiveStyle == null)
        {
            _btnActiveStyle = new GUIStyle(_btnStyle);
            _btnActiveStyle.normal.textColor = new Color(0.35f, 1f, 0.55f, 1f);
            _btnActiveStyle.fontStyle = FontStyle.Bold;
        }
    }

    IEnumerator RefreshLoop()
    {
        // Let AR session + camera permission settle first.
        if (startDelaySeconds > 0f)
            yield return new WaitForSecondsRealtime(startDelaySeconds);

        // Fetch local weather at startup and repeat without requiring a HUD button.
        yield return FetchOnce(allowGps: requestGps);
        yield return PeriodicRefresh();
    }

    IEnumerator PeriodicRefresh()
    {
        while (enabled)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(60f, refreshIntervalSeconds));
            yield return FetchOnce(allowGps: requestGps);
        }
    }

    IEnumerator FetchOnce(bool allowGps)
    {
        Refreshing = true;
        double lat = fallbackLatitude;
        double lon = fallbackLongitude;
        bool haveGps = false;

        if (allowGps)
        {
            yield return TryGetGps(v =>
            {
                lat = v.x;
                lon = v.y;
                haveGps = true;
            });
        }

        if (!haveGps)
        {
            if (allowGps && !useFallbackWhenGpsFails)
            {
                _weatherText = "定位失败";
                Refreshing = false;
                yield break;
            }
#if !UNITY_EDITOR
            if (allowGps)
                Debug.LogWarning("[ARWeatherHUD] GPS unavailable, using fallback coordinates.");
#endif
        }

        string weather = null;
        LocationText = haveGps ? "当前位置" : "默认北京";
        string lastError = null;
        var nearest = FindNearestStation(lat, lon);

        // 1) 中国天气网实况（约几十分钟更新，最接近手机天气 App）
        if (nearest.HasValue && !string.IsNullOrEmpty(nearest.Value.WeatherCnId))
        {
            string skUrl = "https://d1.weather.com.cn/sk_2d/" + nearest.Value.WeatherCnId + ".html?_=" +
                           DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            yield return TryFetch(skUrl, "Mozilla/5.0", "https://www.weather.com.cn/", body =>
            {
                if (!TryParseQuotedField(body, "weather", out string w)) return false;
                weather = w;
                return true;
            }, err => lastError = err);
        }

        // 2) Open-Meteo 当前实况（约 15 分钟）
        if (string.IsNullOrEmpty(weather))
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}&current=weather_code&timezone=Asia%2FShanghai",
                lat, lon);
            yield return TryFetch(url, "JHYX-Weather/1.0", null, body =>
            {
                if (!TryParseIntField(body, "weather_code", out int code)) return false;
                weather = WeatherCodeToChinese(code);
                return !string.IsNullOrEmpty(weather);
            }, err => lastError = err);
        }

        // 3) CMA：今天的白天/夜间预报（不是昨天，也不是整段预报的第一天）
        if (string.IsNullOrEmpty(weather) && nearest.HasValue && !string.IsNullOrEmpty(nearest.Value.CmaId))
        {
            string viewUrl = "https://weather.cma.cn/api/weather/view?stationid=" +
                             UnityWebRequest.EscapeURL(nearest.Value.CmaId);
            yield return TryFetch(viewUrl, "Mozilla/5.0", "https://weather.cma.cn/", body =>
            {
                if (!TryParseCmaTodayOrNight(body, out string w)) return false;
                weather = w;
                return true;
            }, err => lastError = err);
        }

        // 4) wttr.in 当前条件
        if (string.IsNullOrEmpty(weather))
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://wttr.in/{0:F2},{1:F2}?format=j1", lat, lon);
            yield return TryFetch(url, "JHYX-Weather/1.0", null, body =>
            {
                if (!TryParseQuotedField(body, "weatherCode", out string codeStr) ||
                    !int.TryParse(codeStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                    return false;
                weather = WttrCodeToChinese(code);
                return !string.IsNullOrEmpty(weather);
            }, err => lastError = err);
        }

        // 5) met.no 当前小时
        if (string.IsNullOrEmpty(weather))
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.met.no/weatherapi/locationforecast/2.0/compact?lat={0:F4}&lon={1:F4}", lat, lon);
            yield return TryFetch(url, "JHYXWeather/1.0 (Unity AR app)", null, body =>
            {
                if (!TryParseQuotedField(body, "symbol_code", out string symbol)) return false;
                weather = MetSymbolToChinese(symbol);
                return !string.IsNullOrEmpty(weather);
            }, err => lastError = err);
        }

        if (!string.IsNullOrEmpty(weather))
        {
            _lastLiveText = NormalizeChineseWeather(weather);
            _lastLiveKind = TextToKind(_lastLiveText);
            SetWeatherDisplay(NormalizeChineseWeather(weather));
            Debug.Log("[ARWeatherHUD] " + _weatherText + " (" + _kind + ")");
        }
        else
        {
            SetWeatherDisplay("天气离线");
            Debug.LogWarning("[ARWeatherHUD] all sources failed. last=" + lastError);
        }
        Refreshing = false;
    }

    void SetWeatherDisplay(string text)
    {
        SetWeatherDisplay(text, TextToKind(text), force: false);
    }

    void SetWeatherDisplay(string text, WeatherKind kind, bool force)
    {
        if (string.IsNullOrEmpty(text)) text = "未知";
        // Network updates must not stomp a debug lock.
        if (!force && _debugLocked) return;
        if (!force && text == _weatherText && kind == _kind) return;
        _weatherText = text;
        _kind = kind;
        EnsureVfx();
        if (weatherVfx != null)
            weatherVfx.SetWeather(_kind);
        WeatherChanged?.Invoke(_kind, _weatherText);
    }

    /// <summary>Map Chinese weather phrase → VFX category.</summary>
    public static WeatherKind TextToKind(string text)
    {
        if (string.IsNullOrEmpty(text)) return WeatherKind.Unknown;
        if (text.Contains("离线") || text.Contains("失败") || text.Contains("未知"))
            return WeatherKind.Unknown;

        // More specific phrases first.
        if (text.Contains("雷") || text.Contains("雹")) return WeatherKind.Thunder;
        if (text.Contains("冻雨") || text.Contains("雨夹雪") || text.Contains("霰")) return WeatherKind.Sleet;
        if (text.Contains("暴雪") || text.Contains("大雪")) return WeatherKind.HeavySnow;
        if (text.Contains("中雪")) return WeatherKind.Snow;
        if (text.Contains("小雪") || text.Contains("雪")) return WeatherKind.LightSnow;
        if (text.Contains("暴雨") || text.Contains("大雨") || text.Contains("强阵雨")) return WeatherKind.HeavyRain;
        if (text.Contains("中雨")) return WeatherKind.Rain;
        if (text.Contains("小雨") || text.Contains("毛毛雨") || text.Contains("阵雨") || text.Contains("雨"))
            return WeatherKind.LightRain;
        if (text.Contains("霾") || text.Contains("烟")) return WeatherKind.Haze;
        if (text.Contains("雾")) return WeatherKind.Fog;
        if (text.Contains("阴")) return WeatherKind.Overcast;
        if (text.Contains("多云") || text.Contains("少云")) return WeatherKind.Cloudy;
        if (text.Contains("晴")) return WeatherKind.Clear;
        return WeatherKind.Unknown;
    }

    IEnumerator TryFetch(string url, string userAgent, string referer, Func<string, bool> parse, Action<string> onError)
    {
        using (var req = UnityWebRequest.Get(url))
        {
            req.timeout = 8;
            if (!string.IsNullOrEmpty(userAgent))
                req.SetRequestHeader("User-Agent", userAgent);
            if (!string.IsNullOrEmpty(referer))
                req.SetRequestHeader("Referer", referer);
            req.SetRequestHeader("Accept", "application/json,text/plain,*/*");

            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                onError?.Invoke(url + " -> " + req.error + " (" + req.responseCode + ")");
                yield break;
            }

            string body = req.downloadHandler != null ? req.downloadHandler.text : null;
            if (string.IsNullOrEmpty(body) || !parse(body))
                onError?.Invoke(url + " -> parse failed");
        }
    }

    IEnumerator TryGetGps(Action<Vector2> onOk) => TryGetDeviceLocation(onOk, locationTimeoutSeconds);

    public static IEnumerator TryGetDeviceLocation(Action<Vector2> onOk = null, float timeoutSeconds = 12f)
    {
        float gpsTimeout = Mathf.Max(3f, timeoutSeconds);
#if UNITY_EDITOR
        yield break;
#else
#if UNITY_ANDROID
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.FineLocation))
        {
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.FineLocation);
            float waitPerm = 0f;
            while (waitPerm < 8f &&
                   !UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.FineLocation))
            {
                waitPerm += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.FineLocation))
            yield break;
#endif
        if (!Input.location.isEnabledByUser)
            yield break;

        if (Input.location.status == LocationServiceStatus.Stopped)
            Input.location.Start(50f, 5f);

        float t = 0f;
        while (Input.location.status == LocationServiceStatus.Initializing && t < gpsTimeout)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }

        if (Input.location.status != LocationServiceStatus.Running)
            yield break;

        var last = Input.location.lastData;
        if (last.horizontalAccuracy < 0f)
            yield break;

        onOk?.Invoke(new Vector2((float)last.latitude, (float)last.longitude));
#endif
    }

    static Station? FindNearestStation(double lat, double lon)
    {
        int bestIndex = -1;
        double best = double.MaxValue;
        for (int i = 0; i < CmaStations.Length; i++)
        {
            double dlat = CmaStations[i].Lat - lat;
            double dlon = CmaStations[i].Lon - lon;
            double d = dlat * dlat + dlon * dlon;
            if (d < best)
            {
                best = d;
                bestIndex = i;
            }
        }
        return bestIndex >= 0 ? CmaStations[bestIndex] : (Station?)null;
    }

    static DateTime ChinaNow()
    {
        return DateTime.UtcNow.AddHours(8);
    }

    /// <summary>
    /// CMA /weather/view：取「今天」的白天或夜间预报（18:00~次日06:00 用 nightText）。
    /// </summary>
    static bool TryParseCmaTodayOrNight(string json, out string weather)
    {
        weather = null;
        if (string.IsNullOrEmpty(json)) return false;

        var now = ChinaNow();
        string today = now.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        bool useNight = now.Hour < 6 || now.Hour >= 18;

        // Prefer the daily block whose date matches today.
        string dateToken = "\"date\":\"" + today + "\"";
        int dateIdx = json.IndexOf(dateToken, StringComparison.Ordinal);
        string slice = dateIdx >= 0 ? json.Substring(dateIdx, Math.Min(400, json.Length - dateIdx)) : json;

        string key = useNight ? "nightText" : "dayText";
        if (TryParseQuotedField(slice, key, out weather) && !string.IsNullOrEmpty(weather))
            return true;

        // Fallback: opposite period, then first available today-ish fields.
        string alt = useNight ? "dayText" : "nightText";
        if (TryParseQuotedField(slice, alt, out weather) && !string.IsNullOrEmpty(weather))
            return true;

        return TryParseQuotedField(json, "dayText", out weather) && !string.IsNullOrEmpty(weather);
    }

    static bool TryParseIntField(string json, string key, out int value)
    {
        value = -1;
        if (!TryFindFieldValue(json, key, out string raw)) return false;
        return int.TryParse(raw.Trim().Trim('"'), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    static bool TryParseQuotedField(string json, string key, out string value)
    {
        value = null;
        if (!TryFindFieldValue(json, key, out string raw)) return false;
        value = raw.Trim().Trim('"');
        return !string.IsNullOrEmpty(value);
    }

    static bool TryFindFieldValue(string json, string key, out string raw)
    {
        raw = null;
        if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(key)) return false;

        string token = "\"" + key + "\"";
        int i = json.IndexOf(token, StringComparison.Ordinal);
        if (i < 0) return false;
        i = json.IndexOf(':', i + token.Length);
        if (i < 0) return false;
        i++;
        while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
        if (i >= json.Length) return false;

        if (json[i] == '"')
        {
            int end = json.IndexOf('"', i + 1);
            if (end < 0) return false;
            raw = json.Substring(i, end - i + 1);
            return true;
        }

        var sb = new StringBuilder(16);
        while (i < json.Length)
        {
            char c = json[i];
            if (c == ',' || c == '}' || c == ']' || char.IsWhiteSpace(c)) break;
            sb.Append(c);
            i++;
        }

        raw = sb.ToString();
        return raw.Length > 0;
    }

    static string NormalizeChineseWeather(string text)
    {
        if (string.IsNullOrEmpty(text)) return "未知";
        text = text.Trim();
        if (text.Length > 6)
        {
            int turn = text.IndexOf('转');
            if (turn > 0) text = text.Substring(0, turn);
            if (text.Length > 6) text = text.Substring(0, 6);
        }
        return text;
    }

    public static string WeatherCodeToChinese(int code)
    {
        switch (code)
        {
            case 0:
            case 1: return "晴";
            case 2: return "多云";
            case 3: return "阴";
            case 45:
            case 48: return "雾";
            case 51:
            case 53:
            case 55:
            case 56:
            case 57:
            case 61:
            case 80: return "小雨";
            case 63:
            case 81: return "中雨";
            case 65:
            case 82: return "大雨";
            case 66:
            case 67: return "冻雨";
            case 71:
            case 85: return "小雪";
            case 73:
            case 86: return "中雪";
            case 75:
            case 77: return "大雪";
            case 95: return "雷阵雨";
            case 96:
            case 99: return "雷暴冰雹";
            default:
                if (code >= 50 && code < 60) return "小雨";
                if (code >= 60 && code < 70) return "雨";
                if (code >= 70 && code < 80) return "雪";
                if (code >= 80 && code < 90) return "阵雨";
                return "未知";
        }
    }

    static string WttrCodeToChinese(int code)
    {
        switch (code)
        {
            case 113: return "晴";
            case 116: return "多云";
            case 119:
            case 122: return "阴";
            case 143:
            case 248:
            case 260: return "雾";
            case 176:
            case 263:
            case 266:
            case 293:
            case 296: return "小雨";
            case 299:
            case 302:
            case 353: return "中雨";
            case 305:
            case 308:
            case 356:
            case 359: return "大雨";
            case 200:
            case 386:
            case 389:
            case 392:
            case 395: return "雷阵雨";
            case 179:
            case 227:
            case 323:
            case 326: return "小雪";
            case 329:
            case 332:
            case 335:
            case 338:
            case 368:
            case 371: return "中雪";
            case 230: return "大雪";
            case 149: return "霾";
            default:
                if (code >= 200 && code < 300) return "雷阵雨";
                if (code >= 300 && code < 400) return "雨";
                return "多云";
        }
    }

    static string MetSymbolToChinese(string symbol)
    {
        if (string.IsNullOrEmpty(symbol)) return null;
        symbol = symbol.ToLowerInvariant();
        int us = symbol.IndexOf('_');
        string core = us > 0 ? symbol.Substring(0, us) : symbol;

        switch (core)
        {
            case "clearsky":
            case "fair": return "晴";
            case "partlycloudy": return "多云";
            case "cloudy": return "阴";
            case "fog": return "雾";
            case "lightrain":
            case "lightrainshowers": return "小雨";
            case "rain":
            case "rainshowers": return "中雨";
            case "heavyrain":
            case "heavyrainshowers": return "大雨";
            case "lightsleet":
            case "sleet":
            case "heavysleet":
            case "lightsleetshowers":
            case "sleetshowers":
            case "heavysleetshowers": return "冻雨";
            case "lightsnow":
            case "lightsnowshowers": return "小雪";
            case "snow":
            case "snowshowers": return "中雪";
            case "heavysnow":
            case "heavysnowshowers": return "大雪";
            default:
                if (core.Contains("thunder")) return "雷阵雨";
                if (core.Contains("snow")) return "雪";
                if (core.Contains("rain")) return "雨";
                return "多云";
        }
    }
}

/// <summary>Coarse weather category for HUD / future VFX.</summary>
public enum WeatherKind
{
    Unknown = 0,
    Clear,
    Cloudy,
    Overcast,
    Fog,
    Haze,
    LightRain,
    Rain,
    HeavyRain,
    Thunder,
    Sleet,
    LightSnow,
    Snow,
    HeavySnow,
}
