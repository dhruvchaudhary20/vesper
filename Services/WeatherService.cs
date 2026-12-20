using System;
using System.Collections;
using System.Collections.Generic;
using System.Device.Location;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Vesper.Models;

namespace Vesper.Services
{
    public sealed class WeatherService : IDisposable
    {
        private readonly HttpClient _http;
        private readonly object _lock = new object();
        private Timer _timer;
        private WeatherData _current = new WeatherData();
        private AppSettings _settings;
        private volatile bool _disposed;
        private int _fetching;

        public event Action<WeatherData> WeatherUpdated;

        public WeatherData Current
        {
            get { lock (_lock) { return _current; } }
        }

        public WeatherService(AppSettings settings)
        {
            _settings = settings;
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            _http = new HttpClient();
            _http.Timeout = TimeSpan.FromSeconds(10);
            try { _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Vesper-Windows/1.1 (personal-weather-widget)"); } catch { }
        }

        public void Start()
        {
            _timer = new Timer(delegate { RefreshNow(); }, null, 250, 20 * 60 * 1000);
        }

        public void UpdateSettings(AppSettings settings)
        {
            _settings = settings;
            RefreshNow();
        }

        public void RefreshNow()
        {
            if (_disposed) return;
            if (Interlocked.Exchange(ref _fetching, 1) == 1) return;
            Task.Run(new Action(FetchAsync));
        }

        private async void FetchAsync()
        {
            try
            {
                double lat = _settings.WeatherLat;
                double lon = _settings.WeatherLon;
                string city = _settings.WeatherCity ?? "";

                if (!_settings.WeatherHasCoords)
                {
                    bool located = false;

                    // 1. Prefer exact Windows Location Services (GPS / Wi-Fi) so villages/towns match phone weather!
                    CitySearchResult gpsLoc = await TryDetectDeviceLocationAsync(3500);
                    if (gpsLoc != null)
                    {
                        lat = gpsLoc.Latitude;
                        lon = gpsLoc.Longitude;
                        city = gpsLoc.Name;
                        located = true;
                    }

                    // 2. Fall back to IP geolocation only if Windows Location is off/unavailable
                    if (!located)
                    {
                        try
                        {
                            string ipJson = await _http.GetStringAsync("https://ipwho.is/");
                            JavaScriptSerializer ser = new JavaScriptSerializer();
                            Dictionary<string, object> ipObj = ser.Deserialize<Dictionary<string, object>>(ipJson);
                            if (ipObj != null && ipObj.ContainsKey("latitude") && ipObj.ContainsKey("longitude"))
                            {
                                lat = Convert.ToDouble(ipObj["latitude"], CultureInfo.InvariantCulture);
                                lon = Convert.ToDouble(ipObj["longitude"], CultureInfo.InvariantCulture);
                                if (ipObj.ContainsKey("city") && ipObj["city"] != null)
                                    city = ipObj["city"].ToString();
                                located = true;
                            }
                        }
                        catch { }
                    }

                    if (!located)
                    {
                        Publish(new WeatherData
                        {
                            HasData = false,
                            StatusMessage = "Set location in Settings"
                        });
                        return;
                    }
                }

                string url = string.Format(
                    CultureInfo.InvariantCulture,
                    "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m,is_day&hourly=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=2",
                    lat, lon);

                string json = await _http.GetStringAsync(url);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                if (root == null || !root.ContainsKey("current"))
                {
                    Publish(new WeatherData { HasData = false, StatusMessage = "Weather unavailable" });
                    return;
                }

                Dictionary<string, object> cur = root["current"] as Dictionary<string, object>;
                WeatherData data = new WeatherData
                {
                    HasData = true,
                    CityName = string.IsNullOrEmpty(city) ? "Local" : city,
                    TempC = GetDouble(cur, "temperature_2m"),
                    FeelsLikeC = GetDouble(cur, "apparent_temperature"),
                    Humidity = (int)Math.Round(GetDouble(cur, "relative_humidity_2m")),
                    WindKmh = GetDouble(cur, "wind_speed_10m"),
                    WeatherCode = (int)Math.Round(GetDouble(cur, "weather_code")),
                    IsDay = GetDouble(cur, "is_day") >= 0.5,
                    LastUpdatedLocal = DateTime.Now
                };
                data.Condition = DescribeWmoCode(data.WeatherCode, data.IsDay);

                if (root.ContainsKey("daily"))
                {
                    Dictionary<string, object> daily = root["daily"] as Dictionary<string, object>;
                    IList maxArr = GetList(daily, "temperature_2m_max");
                    IList minArr = GetList(daily, "temperature_2m_min");
                    if (maxArr != null && maxArr.Count > 0) data.HighC = Convert.ToDouble(maxArr[0], CultureInfo.InvariantCulture);
                    if (minArr != null && minArr.Count > 0) data.LowC = Convert.ToDouble(minArr[0], CultureInfo.InvariantCulture);
                }

                if (root.ContainsKey("hourly"))
                {
                    Dictionary<string, object> hourly = root["hourly"] as Dictionary<string, object>;
                    IList times = GetList(hourly, "time");
                    IList temps = GetList(hourly, "temperature_2m");
                    IList codes = GetList(hourly, "weather_code");
                    if (times != null && temps != null && codes != null)
                    {
                        DateTime now = DateTime.Now;
                        int added = 0;
                        for (int i = 0; i < times.Count && added < 6; i++)
                        {
                            DateTime dt;
                            if (!DateTime.TryParse(times[i].ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out dt))
                                continue;
                            if (dt < now.AddMinutes(-15)) continue;
                            data.Hourly.Add(new HourlyForecastItem
                            {
                                HourLabel = added == 0 ? "Now" : dt.ToString("HH:00"),
                                TempC = Convert.ToDouble(temps[i], CultureInfo.InvariantCulture),
                                WeatherCode = (int)Math.Round(Convert.ToDouble(codes[i], CultureInfo.InvariantCulture))
                            });
                            added++;
                        }
                    }
                }

                Publish(data);
            }
            catch
            {
                WeatherData prev = Current;
                if (!prev.HasData)
                {
                    Publish(new WeatherData
                    {
                        HasData = false,
                        StatusMessage = "Offline — retrying later"
                    });
                }
            }
            finally
            {
                Interlocked.Exchange(ref _fetching, 0);
            }
        }

        public async Task<CitySearchResult> TryDetectDeviceLocationAsync(int timeoutMs)
        {
            GeoCoordinate coord = await Task.Run(new Func<GeoCoordinate>(delegate
            {
                try
                {
                    using (GeoCoordinateWatcher watcher = new GeoCoordinateWatcher(GeoPositionAccuracy.High))
                    {
                        ManualResetEvent done = new ManualResetEvent(false);
                        GeoCoordinate found = null;
                        watcher.PositionChanged += delegate(object s, GeoPositionChangedEventArgs<GeoCoordinate> e)
                        {
                            if (e != null && e.Position != null && e.Position.Location != null && !e.Position.Location.IsUnknown)
                            {
                                found = e.Position.Location;
                                done.Set();
                            }
                        };
                        watcher.StatusChanged += delegate(object s, GeoPositionStatusChangedEventArgs e)
                        {
                            if (e.Status == GeoPositionStatus.Disabled || e.Status == GeoPositionStatus.NoData)
                                done.Set();
                        };

                        if (watcher.TryStart(false, TimeSpan.FromMilliseconds(Math.Min(1500, timeoutMs))))
                        {
                            if (watcher.Position != null && watcher.Position.Location != null && !watcher.Position.Location.IsUnknown)
                                found = watcher.Position.Location;
                            else
                                done.WaitOne(timeoutMs);
                        }
                        watcher.Stop();
                        return found;
                    }
                }
                catch
                {
                    return null;
                }
            }));

            if (coord == null || coord.IsUnknown) return null;

            CitySearchResult rev = await ReverseGeocodeAsync(coord.Latitude, coord.Longitude);
            if (rev != null) return rev;

            return new CitySearchResult
            {
                Name = string.Format(CultureInfo.InvariantCulture, "{0:F3}, {1:F3}", coord.Latitude, coord.Longitude),
                Region = "Device Location",
                Country = "",
                Source = "GPS",
                Latitude = coord.Latitude,
                Longitude = coord.Longitude
            };
        }

        public async Task<CitySearchResult> ReverseGeocodeAsync(double lat, double lon)
        {
            try
            {
                string url = string.Format(
                    CultureInfo.InvariantCulture,
                    "https://nominatim.openstreetmap.org/reverse?lat={0:F5}&lon={1:F5}&format=jsonv2&addressdetails=1&zoom=16",
                    lat, lon);
                string json = await _http.GetStringAsync(url);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> o = js.Deserialize<Dictionary<string, object>>(json);
                if (o == null) return null;

                Dictionary<string, object> addr = o.ContainsKey("address") ? (o["address"] as Dictionary<string, object>) : null;
                string name = PickMostLocalName(addr, GetString(o, "name"));
                if (string.IsNullOrEmpty(name)) name = "Local Area";

                string region = BuildRegionString(addr, name);
                string country = GetString(addr, "country");
                string postcode = GetString(addr, "postcode");

                return new CitySearchResult
                {
                    Name = name,
                    Region = region,
                    Country = country,
                    Postcode = postcode,
                    Source = "GPS",
                    Latitude = lat,
                    Longitude = lon
                };
            }
            catch
            {
                return null;
            }
        }

        public async Task<List<CitySearchResult>> SearchCitiesAsync(string query)
        {
            List<CitySearchResult> combined = new List<CitySearchResult>();
            if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
                return combined;

            string q = query.Trim();

            // 1. Direct lat, lon coordinates (e.g. "28.6139, 77.2090")
            double lat, lon;
            if (TryParseCoordinates(q, out lat, out lon))
            {
                CitySearchResult rev = await ReverseGeocodeAsync(lat, lon);
                if (rev != null)
                {
                    rev.Source = "Coords";
                    combined.Add(rev);
                }
                else
                {
                    combined.Add(new CitySearchResult
                    {
                        Name = string.Format(CultureInfo.InvariantCulture, "{0:F4}, {1:F4}", lat, lon),
                        Region = "Custom Coordinates",
                        Country = "",
                        Source = "Coords",
                        Latitude = lat,
                        Longitude = lon
                    });
                }
                return combined;
            }

            // 2. Parallel hyper-local lookup: OSM Nominatim + Photon (Komoot/OSM) + Open-Meteo
            Task<List<CitySearchResult>> tNom = SearchNominatimAsync(q);
            Task<List<CitySearchResult>> tPho = SearchPhotonAsync(q);
            Task<List<CitySearchResult>> tOm = SearchOpenMeteoAsync(q);

            await Task.WhenAll(tNom, tPho, tOm);

            AddDeduplicated(combined, tNom.Result);
            AddDeduplicated(combined, tPho.Result);
            AddDeduplicated(combined, tOm.Result);

            if (combined.Count > 14)
                combined.RemoveRange(14, combined.Count - 14);

            return combined;
        }

        private async Task<List<CitySearchResult>> SearchNominatimAsync(string q)
        {
            List<CitySearchResult> list = new List<CitySearchResult>();
            try
            {
                string url = "https://nominatim.openstreetmap.org/search?q=" + Uri.EscapeDataString(q)
                    + "&format=jsonv2&addressdetails=1&limit=10";
                string json = await _http.GetStringAsync(url);
                JavaScriptSerializer js = new JavaScriptSerializer();
                IList arr = js.Deserialize<object>(json) as IList;
                if (arr == null) return list;

                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> o = arr[i] as Dictionary<string, object>;
                    if (o == null) continue;
                    Dictionary<string, object> addr = o.ContainsKey("address") ? (o["address"] as Dictionary<string, object>) : null;
                    string rawName = GetString(o, "name");
                    string postcode = GetString(addr, "postcode");
                    string name = (!string.IsNullOrEmpty(rawName) && !EqualsIgnoreCase(rawName, postcode))
                        ? rawName
                        : PickMostLocalName(addr, rawName);
                    if (string.IsNullOrEmpty(name)) continue;

                    list.Add(new CitySearchResult
                    {
                        Name = name,
                        Region = BuildRegionString(addr, name),
                        Country = GetString(addr, "country"),
                        Postcode = postcode,
                        Source = "OSM",
                        Latitude = GetDouble(o, "lat"),
                        Longitude = GetDouble(o, "lon")
                    });
                }
            }
            catch { }
            return list;
        }

        private async Task<List<CitySearchResult>> SearchPhotonAsync(string q)
        {
            List<CitySearchResult> list = new List<CitySearchResult>();
            try
            {
                string url = "https://photon.komoot.io/api/?q=" + Uri.EscapeDataString(q) + "&limit=10";
                string json = await _http.GetStringAsync(url);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                IList feats = GetList(root, "features");
                if (feats == null) return list;

                for (int i = 0; i < feats.Count; i++)
                {
                    Dictionary<string, object> f = feats[i] as Dictionary<string, object>;
                    if (f == null) continue;
                    Dictionary<string, object> props = f.ContainsKey("properties") ? (f["properties"] as Dictionary<string, object>) : null;
                    Dictionary<string, object> geom = f.ContainsKey("geometry") ? (f["geometry"] as Dictionary<string, object>) : null;
                    IList coords = GetList(geom, "coordinates");
                    if (props == null || coords == null || coords.Count < 2) continue;

                    string name = GetString(props, "name");
                    if (string.IsNullOrEmpty(name)) name = GetString(props, "city");
                    if (string.IsNullOrEmpty(name)) continue;

                    List<string> regParts = new List<string>();
                    string city = GetString(props, "city");
                    string county = GetString(props, "county");
                    string state = GetString(props, "state");
                    if (!string.IsNullOrEmpty(city) && !EqualsIgnoreCase(city, name)) regParts.Add(city);
                    if (!string.IsNullOrEmpty(county) && !EqualsIgnoreCase(county, name) && !EqualsIgnoreCase(county, city)) regParts.Add(county);
                    if (!string.IsNullOrEmpty(state) && !EqualsIgnoreCase(state, name)) regParts.Add(state);

                    list.Add(new CitySearchResult
                    {
                        Name = name,
                        Region = string.Join(", ", regParts.ToArray()),
                        Country = GetString(props, "country"),
                        Postcode = GetString(props, "postcode"),
                        Source = "Photon",
                        Longitude = Convert.ToDouble(coords[0], CultureInfo.InvariantCulture),
                        Latitude = Convert.ToDouble(coords[1], CultureInfo.InvariantCulture)
                    });
                }
            }
            catch { }
            return list;
        }

        private async Task<List<CitySearchResult>> SearchOpenMeteoAsync(string q)
        {
            List<CitySearchResult> list = new List<CitySearchResult>();
            try
            {
                string url = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(q) + "&count=8&language=en&format=json";
                string json = await _http.GetStringAsync(url);
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                IList arr = GetList(root, "results");
                if (arr == null) return list;

                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> o = arr[i] as Dictionary<string, object>;
                    if (o == null) continue;
                    List<string> regParts = new List<string>();
                    string a2 = GetString(o, "admin2");
                    string a1 = GetString(o, "admin1");
                    string name = GetString(o, "name");
                    if (!string.IsNullOrEmpty(a2) && !EqualsIgnoreCase(a2, name)) regParts.Add(a2);
                    if (!string.IsNullOrEmpty(a1) && !EqualsIgnoreCase(a1, name) && !EqualsIgnoreCase(a1, a2)) regParts.Add(a1);

                    list.Add(new CitySearchResult
                    {
                        Name = name,
                        Region = string.Join(", ", regParts.ToArray()),
                        Country = GetString(o, "country"),
                        Postcode = "",
                        Source = "Open-Meteo",
                        Latitude = GetDouble(o, "latitude"),
                        Longitude = GetDouble(o, "longitude")
                    });
                }
            }
            catch { }
            return list;
        }

        private static void AddDeduplicated(List<CitySearchResult> dest, List<CitySearchResult> incoming)
        {
            if (incoming == null) return;
            for (int i = 0; i < incoming.Count; i++)
            {
                CitySearchResult item = incoming[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Name)) continue;
                string norm = NormalizePlaceName(item.Name);

                bool dup = false;
                for (int j = 0; j < dest.Count; j++)
                {
                    CitySearchResult ex = dest[j];
                    bool close = Math.Abs(ex.Latitude - item.Latitude) < 0.045 && Math.Abs(ex.Longitude - item.Longitude) < 0.045;
                    if (close && NormalizePlaceName(ex.Name) == norm)
                    {
                        // Keep richer metadata if the existing entry missed a postcode
                        if (string.IsNullOrEmpty(ex.Postcode) && !string.IsNullOrEmpty(item.Postcode))
                            ex.Postcode = item.Postcode;
                        if (string.IsNullOrEmpty(ex.Region) && !string.IsNullOrEmpty(item.Region))
                            ex.Region = item.Region;
                        dup = true;
                        break;
                    }
                }
                if (!dup) dest.Add(item);
            }
        }

        private static string PickMostLocalName(Dictionary<string, object> addr, string fallback)
        {
            if (addr != null)
            {
                string[] keys = new string[]
                {
                    "village", "hamlet", "neighbourhood", "suburb", "quarter",
                    "city_district", "town", "municipality", "city", "county", "state_district"
                };
                for (int i = 0; i < keys.Length; i++)
                {
                    string v = GetString(addr, keys[i]);
                    if (!string.IsNullOrEmpty(v)) return v;
                }
            }
            return fallback ?? "";
        }

        private static string BuildRegionString(Dictionary<string, object> addr, string excludeName)
        {
            if (addr == null) return "";
            List<string> parts = new List<string>();
            string[] keys = new string[] { "county", "state_district", "city", "state" };
            for (int i = 0; i < keys.Length; i++)
            {
                string v = GetString(addr, keys[i]);
                if (string.IsNullOrEmpty(v)) continue;
                if (EqualsIgnoreCase(v, excludeName)) continue;
                bool exists = false;
                for (int j = 0; j < parts.Count; j++)
                    if (EqualsIgnoreCase(parts[j], v)) { exists = true; break; }
                if (!exists) parts.Add(v);
            }
            return string.Join(", ", parts.ToArray());
        }

        private static bool TryParseCoordinates(string input, out double lat, out double lon)
        {
            lat = 0; lon = 0;
            Match m = Regex.Match(input, @"^\s*(-?\d+(?:\.\d+)?)\s*[,;\s]\s*(-?\d+(?:\.\d+)?)\s*$");
            if (!m.Success) return false;
            if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out lat)) return false;
            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out lon)) return false;
            return lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180;
        }

        private static string NormalizePlaceName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string lower = s.ToLowerInvariant().Trim();
            lower = lower.Replace("ā", "a").Replace("ī", "i").Replace("ū", "u").Replace("ē", "e").Replace("ō", "o");
            lower = Regex.Replace(lower, @"[^a-z0-9]", "");
            return lower;
        }

        private static bool EqualsIgnoreCase(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static string DescribeWmoCode(int code, bool isDay)
        {
            if (code == 0) return isDay ? "Clear" : "Clear Night";
            if (code == 1) return "Mainly Clear";
            if (code == 2) return "Partly Cloudy";
            if (code == 3) return "Overcast";
            if (code == 45 || code == 48) return "Fog";
            if (code >= 51 && code <= 57) return "Drizzle";
            if (code >= 61 && code <= 65) return "Rain";
            if (code == 66 || code == 67) return "Freezing Rain";
            if (code >= 71 && code <= 77) return "Snow";
            if (code >= 80 && code <= 82) return "Showers";
            if (code == 85 || code == 86) return "Snow Showers";
            if (code >= 95) return "Thunderstorm";
            return "Cloudy";
        }

        public static string FormatTemp(double tempC, bool useFahrenheit)
        {
            if (useFahrenheit)
                return Math.Round(tempC * 9.0 / 5.0 + 32.0).ToString("0") + "°";
            return Math.Round(tempC).ToString("0") + "°";
        }

        private void Publish(WeatherData d)
        {
            lock (_lock) { _current = d; }
            Action<WeatherData> h = WeatherUpdated;
            if (h != null) h(d);
        }

        private static double GetDouble(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToDouble(d[key], CultureInfo.InvariantCulture); } catch { return 0; }
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return d[key].ToString();
        }

        private static IList GetList(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key] as IList;
        }

        public void Dispose()
        {
            _disposed = true;
            if (_timer != null) _timer.Dispose();
            try { _http.Dispose(); } catch { }
        }
    }
}
