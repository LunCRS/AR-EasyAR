using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Scripting;

namespace CityBuilder
{
    [Serializable, Preserve] public sealed class CityBackendConfig
    {
        public string url;
        public string publishableKey;
        public string emailRedirectTo;
    }
    [Serializable, Preserve] public sealed class BackendUser { public string id; public string email; }
    [Serializable, Preserve] public sealed class BackendSession
    {
        public string access_token;
        public string refresh_token;
        public long expires_at;
        public int expires_in;
        public BackendUser user;
    }
    [Serializable, Preserve] public sealed class BackendProfile { public string id; public string display_name; }
    [Serializable, Preserve] public sealed class BackendCity
    {
        public string id;
        public string owner_id;
        public string name;
        public string slug;
        public string description;
        public string collaboration_mode;
    }
    [Serializable, Preserve] public sealed class BackendCitySave
    {
        public string city_id;
        public long revision;
        public CitySaveData snapshot;
        public string last_write_id;
        public string updated_at;
    }

    /// <summary>Small REST client; no Supabase SDK or additional Unity package is required.</summary>
    public sealed partial class CityBackendClient : MonoBehaviour
    {
        private static CityBackendClient instance;
        public static CityBackendClient Instance
        {
            get
            {
                if (!instance)
                {
                    instance = new GameObject("City backend").AddComponent<CityBackendClient>();
                    DontDestroyOnLoad(instance.gameObject);
                    var asset = Resources.Load<TextAsset>("CityBackendConfig");
                    if (asset) instance.config = JsonUtility.FromJson<CityBackendConfig>(asset.text);
                }
                return instance;
            }
        }
        private CityBackendConfig config;
        public BackendSession Session { get; private set; }
        public BackendProfile Profile { get; private set; }
        public BackendCity[] Cities { get; private set; } = new BackendCity[0];
        public BackendCity SelectedCity { get; private set; }
        public string Error { get; private set; }
        public string ErrorCode { get; private set; }
        public bool UserOperationActive { get; set; }
        public BackendCitySave CloudSave { get; private set; }
        public string SessionStorageNotice { get; private set; }
        public bool HasSession => Session != null && Session.user != null && !string.IsNullOrEmpty(Session.access_token);
        public bool Configured => config != null && Uri.TryCreate(config.url, UriKind.Absolute, out var uri) &&
            uri.Scheme == "https" && !string.IsNullOrWhiteSpace(config.publishableKey) &&
            !config.publishableKey.StartsWith("sb_secret_", StringComparison.Ordinal);
        private string response;
        private long status;

        [Serializable, Preserve] private sealed class Credentials { public string email; public string password; }
        [Serializable, Preserve] private sealed class RefreshBody { public string refresh_token; }
        [Serializable, Preserve] private sealed class NameBody { public string display_name; }
        [Serializable, Preserve] private sealed class CityBody { public string owner_id; public string name; public string slug; public string description = ""; }
        [Serializable, Preserve] private sealed class CityNameBody { public string name; }
        [Serializable, Preserve] private sealed class ProfilesBody { public BackendProfile[] items; }
        [Serializable, Preserve] private sealed class CitiesBody { public BackendCity[] items; }
        [Serializable, Preserve] private sealed class SavesBody { public BackendCitySave[] items; }
        [Serializable, Preserve] private sealed class SaveBody
        {
            public string p_city_id;
            public long p_expected_revision;
            public CitySaveData p_snapshot;
            public string p_write_id;
        }
        [Serializable, Preserve] private sealed class ErrorBody { public string msg; public string message; public string error_description; public string error; public string code; }

        public IEnumerator RestoreSession()
        {
            Error = null;
            if (HasSession) { yield return EnsureSession(); yield break; }
            string token = CitySessionStore.Load();
            if (string.IsNullOrEmpty(token)) yield break;
            Session = new BackendSession { refresh_token = token };
            yield return RefreshSession();
        }

        public IEnumerator SignUp(string email, string password)
        {
            string path = "/auth/v1/signup";
            if (config != null && !string.IsNullOrWhiteSpace(config.emailRedirectTo))
                path += "?redirect_to=" + Uri.EscapeDataString(config.emailRedirectTo);
            yield return Request("POST", path, JsonUtility.ToJson(new Credentials { email = email.Trim(), password = password }), false);
            // Always return to password login after email confirmation; do not accept signup as login.
        }

        public IEnumerator SignIn(string email, string password)
        {
            yield return Request("POST", "/auth/v1/token?grant_type=password",
                JsonUtility.ToJson(new Credentials { email = email.Trim(), password = password }), false);
            if (Error == null)
            {
                AcceptSession();
                if (Error == null) { Profile = null; SelectedCity = null; Cities = new BackendCity[0]; }
            }
        }

        private void AcceptSession()
        {
            BackendSession data;
            try { data = JsonUtility.FromJson<BackendSession>(response); }
            catch (Exception) { Error = "Invalid login response. Please try again."; return; }
            if (data == null || data.user == null || string.IsNullOrEmpty(data.user.id) ||
                string.IsNullOrEmpty(data.access_token) || string.IsNullOrEmpty(data.refresh_token))
            { Error = "The server did not return a valid session."; return; }
            if (data.expires_at <= 0) data.expires_at = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + data.expires_in;
            Session = data;
            SessionStorageNotice = CitySessionStore.Save(data.refresh_token) ? null :
                "Session is kept for this run only; sign in again after restarting the app.";
        }

        private IEnumerator RefreshSession()
        {
            if (Session == null || string.IsNullOrEmpty(Session.refresh_token))
            { Error = "Please sign in again."; yield break; }
            yield return Request("POST", "/auth/v1/token?grant_type=refresh_token",
                JsonUtility.ToJson(new RefreshBody { refresh_token = Session.refresh_token }), false);
            if (Error == null) AcceptSession();
            else if (status == 400 || status == 401 || status == 403)
            {
                Session = null;
                CitySessionStore.Clear();
            }
        }

        private IEnumerator EnsureSession()
        {
            Error = null;
            if (Session == null) { Error = "Please sign in again."; yield break; }
            if (!HasSession || Session.expires_at <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60)
                yield return RefreshSession();
        }

        private IEnumerator AuthRequest(string method, string path, string json = null)
        {
            yield return EnsureSession();
            if (Error != null) yield break;
            yield return Request(method, path, json, true);
            if (status == 401)
            {
                yield return RefreshSession();
                if (Error == null) yield return Request(method, path, json, true);
            }
        }

        public IEnumerator LoadAccount()
        {
            yield return EnsureSession();
            if (Error != null) yield break;
            string uid = Uri.EscapeDataString(Session.user.id);
            yield return AuthRequest("GET", "/rest/v1/profiles?select=id,display_name&id=eq." + uid);
            if (Error != null) yield break;
            var profiles = JsonUtility.FromJson<ProfilesBody>("{\"items\":" + response + "}").items;
            if (profiles == null || profiles.Length != 1)
            { Error = "Your profile is missing. Ask the backend owner to check the signup trigger and permissions."; yield break; }
            Profile = profiles[0];
            yield return AuthRequest("GET", "/rest/v1/cities?select=id,owner_id,name,slug,description,collaboration_mode&owner_id=eq." + uid + "&order=created_at.desc");
            if (Error == null)
                Cities = JsonUtility.FromJson<CitiesBody>("{\"items\":" + response + "}").items ?? new BackendCity[0];
        }

        public IEnumerator SavePlayerName(string name)
        {
            name = (name ?? "").Trim();
            Error = null;
            if (name.Length < 1 || name.Length > 32) { Error = "Player name must be 1-32 characters."; yield break; }
            if (!HasSession) { Error = "Please sign in again."; yield break; }
            yield return AuthRequest("PATCH", "/rest/v1/profiles?id=eq." + Uri.EscapeDataString(Session.user.id),
                JsonUtility.ToJson(new NameBody { display_name = name }));
            if (Error != null) yield break;
            var rows = JsonUtility.FromJson<ProfilesBody>("{\"items\":" + response + "}").items;
            if (rows == null || rows.Length != 1) { Error = "Profile was not updated. Check your account permissions."; yield break; }
            Profile = rows[0];
            PlayerPrefs.SetString(CityOnboarding.PlayerNameKey, Profile.display_name);
            PlayerPrefs.Save();
        }

        public IEnumerator CreateCity(string name, string slug)
        {
            name = (name ?? "").Trim(); slug = (slug ?? "").Trim();
            Error = null;
            if (name.Length < 1 || name.Length > 40) { Error = "City name must be 1-40 characters."; yield break; }
            if (!System.Text.RegularExpressions.Regex.IsMatch(slug, "^[a-z0-9]+(?:-[a-z0-9]+)*$"))
            { Error = "City URL must use lowercase letters, numbers and single hyphens."; yield break; }
            if (!HasSession) { Error = "Please sign in again."; yield break; }
            yield return AuthRequest("POST", "/rest/v1/cities", JsonUtility.ToJson(new CityBody { owner_id = Session.user.id, name = name, slug = slug }));
            if (Error != null) yield break;
            var rows = JsonUtility.FromJson<CitiesBody>("{\"items\":" + response + "}").items;
            if (rows == null || rows.Length != 1) { Error = "City creation was not confirmed. Refresh your cities before retrying."; yield break; }
            SelectedCity = rows[0];
            yield return LoadAccount();
        }

        public IEnumerator RenameSelectedCity(string name)
        {
            name = (name ?? "").Trim(); Error = null;
            if (SelectedCity == null || !HasSession) { Error = "Select a city first."; yield break; }
            if (name.Length < 1 || name.Length > 40) { Error = "City name must be 1-40 characters."; yield break; }
            yield return AuthRequest("PATCH", "/rest/v1/cities?id=eq." + Uri.EscapeDataString(SelectedCity.id) +
                "&owner_id=eq." + Uri.EscapeDataString(Session.user.id), JsonUtility.ToJson(new CityNameBody { name = name }));
            if (Error != null) yield break;
            var rows = JsonUtility.FromJson<CitiesBody>("{\"items\":" + response + "}").items;
            if (rows == null || rows.Length != 1) { Error = "City was not updated. Refresh and try again."; yield break; }
            SelectedCity = rows[0];
            PlayerPrefs.SetString(CityOnboarding.WorldNameKey, SelectedCity.name);
            PlayerPrefs.Save();
        }

        public IEnumerator DeleteCity(BackendCity city)
        {
            Error = null;
            if (city == null || !HasSession || city.owner_id != Session.user.id)
            { Error = "Select one of your cities first."; yield break; }
            yield return AuthRequest("DELETE", "/rest/v1/cities?id=eq." + Uri.EscapeDataString(city.id) +
                "&owner_id=eq." + Uri.EscapeDataString(Session.user.id));
            if (Error != null) yield break;
            var deleted = JsonUtility.FromJson<CitiesBody>("{\"items\":" + response + "}").items;
            if (deleted == null || deleted.Length != 1)
            {
                Error = "The server did not delete this city. Apply the cities owner-delete policy, then try again.";
                yield break;
            }
            if (SelectedCity != null && SelectedCity.id == city.id)
            {
                SelectedCity = null;
                CitySaveStorage.UseScope(null, null);
                PlayerPrefs.DeleteKey(CityOnboarding.WorldNameKey);
                PlayerPrefs.Save();
            }
            yield return LoadAccount();
        }

        public void SelectCity(BackendCity city)
        {
            if (!HasSession || city == null || city.owner_id != Session.user.id) throw new InvalidOperationException("Select an owned city.");
            CitySaveStorage.UseScope(Session.user.id, city.id);
            SelectedCity = city;
            PlayerPrefs.SetString(CityOnboarding.PlayerNameKey, Profile?.display_name ?? "");
            PlayerPrefs.SetString(CityOnboarding.WorldNameKey, city.name);
            PlayerPrefs.Save();
        }

        public IEnumerator SignOut()
        {
            if (HasSession) yield return AuthRequest("POST", "/auth/v1/logout?scope=local", "{}");
            Session = null; Profile = null; SelectedCity = null; Cities = new BackendCity[0]; Error = null;
            CitySessionStore.Clear();
            // Storage scope is cleared only after the outgoing game scene has finished saving.
            PlayerPrefs.DeleteKey(CityOnboarding.PlayerNameKey);
            PlayerPrefs.DeleteKey(CityOnboarding.WorldNameKey);
            PlayerPrefs.Save();
        }

        public IEnumerator ReadCitySave(string cityId)
        {
            CloudSave = null;
            yield return AuthRequest("GET", "/rest/v1/city_saves?select=city_id,revision,snapshot,last_write_id,updated_at&city_id=eq." + Uri.EscapeDataString(cityId));
            if (Error != null) yield break;
            var rows = ParseSaveRows();
            if (Error != null) yield break;
            if (rows != null && rows.Length == 1) CloudSave = rows[0];
            else if (rows == null || rows.Length > 1) Error = "Invalid cloud save response.";
        }

        public IEnumerator WriteCitySave(string cityId, long expectedRevision, CitySaveData snapshot, string writeId)
        {
            CloudSave = null;
            yield return AuthRequest("POST", "/rest/v1/rpc/save_city_snapshot", JsonUtility.ToJson(new SaveBody {
                p_city_id = cityId, p_expected_revision = expectedRevision, p_snapshot = snapshot, p_write_id = writeId
            }));
            if (Error != null) yield break;
            var rows = ParseSaveRows();
            if (Error != null) yield break;
            if (rows == null || rows.Length != 1) Error = "The server did not confirm the city save. It will be checked before retrying.";
            else CloudSave = rows[0];
        }

        private BackendCitySave[] ParseSaveRows()
        {
            try
            {
                var rows = JsonUtility.FromJson<SavesBody>("{\"items\":" + response + "}").items;
                if (rows == null) throw new ArgumentException();
                foreach (var row in rows)
                    if (row == null || row.revision <= 0 || row.snapshot == null || string.IsNullOrEmpty(row.city_id)) throw new ArgumentException();
                return rows;
            }
            catch (Exception) { Error = "Invalid cloud save response. Existing progress has been retained."; return null; }
        }

        private IEnumerator Request(string method, string path, string json, bool authenticated)
        {
            Error = null; ErrorCode = null; response = null; status = 0;
            if (!Configured) { Error = "Configure CityBackendConfig with an HTTPS project URL and publishable key."; yield break; }
            using (var request = new UnityWebRequest(config.url.TrimEnd('/') + path, method))
            {
                request.timeout = 20;
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("apikey", config.publishableKey);
                if (authenticated) request.SetRequestHeader("Authorization", "Bearer " + Session.access_token);
                if (json != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    request.SetRequestHeader("Content-Type", "application/json");
                }
                if (path.StartsWith("/rest/v1/", StringComparison.Ordinal)) request.SetRequestHeader("Prefer", "return=representation");
                yield return request.SendWebRequest();
                status = request.responseCode;
                response = request.downloadHandler.text;
                if (request.result == UnityWebRequest.Result.Success) yield break;
                if (status == 0) { Error = "Cannot reach the server. Check your network and try again."; yield break; }
                ErrorBody details = null;
                try { details = JsonUtility.FromJson<ErrorBody>(response); } catch (Exception) { }
                ErrorCode = details?.code;
                if (details != null && details.code == "23505") Error = "This city URL is already taken. Choose another URL or refresh your cities.";
                else if (status == 429) Error = "Too many requests. Please wait before trying again.";
                else Error = details?.msg ?? details?.error_description ?? details?.message ?? details?.error ?? ("Request failed (HTTP " + status + ").");
            }
        }

        private void OnDestroy() { if (instance == this) instance = null; }
    }
}
