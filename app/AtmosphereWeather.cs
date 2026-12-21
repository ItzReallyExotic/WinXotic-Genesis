using System.Net.Http;
using System.Text.Json;
using System.Globalization;

namespace GHelper;

internal sealed record WeatherReport(string Place, double Latitude, double Longitude, int Code,
    double Celsius, int Clouds, bool Day, DateTimeOffset Updated)
{
    public bool Stale => DateTimeOffset.UtcNow - Updated > TimeSpan.FromHours(1);
    public string Kind => Code switch {
        0 => Day ? "Sun" : "Clear", 1 or 2 or 3 => "Clouds", 45 or 48 => "Fog",
        >=71 and <=77 or 85 or 86 => "Snow", >=95 => "Storm", _ => "Rain" };
    public string Severity => Code switch { 51 or 61 or 71 or 80 => "Light ", 55 or 65 or 75 or 82 or 86 => "Heavy ", 53 or 63 or 73 or 81 => "Moderate ", _=>"" };
    public string Summary => $"{Place}  ·  {Severity}{Kind}  ·  {Celsius:0.#} °C  ·  {(Stale ? "Stale" : "Updated")} {Updated.LocalDateTime:g}";
    public Climate Resolve(Climate c) => c with {
        Weather=Kind, Clouds=Clouds,
        Light=c.Light=="Local" ? Day ? "Day":"Night" : c.Light,
        Density=Code switch { 51 or 61 or 71 or 80 or 85 => 28, 55 or 65 or 75 or 82 or 86 or >=95 => 95, _=>60 } };
}

internal static class LocalWeather
{
    private static readonly HttpClient Client = new(){ Timeout=TimeSpan.FromSeconds(9), MaxResponseContentBufferSize=128000 };
    private static readonly SemaphoreSlim Gate = new(1,1);
    private static DateTimeOffset next;
    private static WeatherReport? Read()
    {
        try { return JsonSerializer.Deserialize<WeatherReport>(AppConfig.GetString("climate_cache","null")); }
        catch(JsonException){ return null; }
    }
    internal static WeatherReport? Report {get; private set;} = Read();
    private sealed record Location(string Place, double Latitude, double Longitude, string Query);
    private static Location? ReadLocation()
    {
        try
        {
            var saved=JsonSerializer.Deserialize<Location>(AppConfig.GetString("climate_location","null"));
            if(saved is { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 } &&
                !string.IsNullOrWhiteSpace(saved.Place)) return saved;
        }
        catch(JsonException) { }
        return Report is { } old ? new(old.Place,old.Latitude,old.Longitude,
            old.Place=="Device location" ? "" : old.Place) : null;
    }
    private static Location? saved=ReadLocation();
    internal static string Query => saved?.Query ?? "";
    internal static bool HasLocation => saved!=null;
    internal static string Status {get;private set;} = "";
    internal static string Summary => (Report?.Summary ?? saved?.Place ?? "Location not set") + Status;
    internal static async Task<bool> Sync(string city="",bool force=false,double? lat=null,double? lon=null)
    {
        if(force) await Gate.WaitAsync();
        else if (!await Gate.WaitAsync(0))return false;
        try
        {
            if(!force && DateTimeOffset.UtcNow<next)return false;
            city=city.Trim();
            string query=lat==null ? city : "";
            if(lat==null && saved!=null && (city.Length==0 || city.Equals(Query,StringComparison.OrdinalIgnoreCase)))
            {
                lat=saved.Latitude;lon=saved.Longitude;city=saved.Place;query=Query;
            }
            if(!force && (saved==null || Report!=null &&
                DateTimeOffset.UtcNow-Report.Updated<TimeSpan.FromMinutes(20)))return false;
            next=DateTimeOffset.UtcNow.AddMinutes(10);
            Status="  ·  Updating";
            if(lat==null && city.Length>0)
            {
                using var places=JsonDocument.Parse(await Client.GetStringAsync(
                    "https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&name="+Uri.EscapeDataString(city)));
                if(!places.RootElement.TryGetProperty("results",out var list)||list.GetArrayLength()==0)
                {Status="  ·  City not found";return false;}
                var p=list[0];
                lat=p.GetProperty("latitude").GetDouble();lon=p.GetProperty("longitude").GetDouble();
                city=string.Join(", ",new[]{"name","admin1","country_code"}.Select(k=>p.TryGetProperty(k,out var v)?v.GetString():null).Where(v=>v!=null));
            }

            if(lat==null || lon==null){Status="  ·  Choose a city first";return false;}
            var location=new Location(city,Math.Round(lat.Value,2),Math.Round(lon.Value,2),query);
            if(location!=saved)
            {
                saved=location;
                Report=null;
                AppConfig.Remove("climate_cache");
                AppConfig.Set("climate_location",JsonSerializer.Serialize(location));
                AppConfig.Flush();
                Atmosphere.Notify();
            }
            var url=FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={lat:F2}&longitude={lon:F2}&current=temperature_2m,weather_code,is_day,cloud_cover,wind_speed_10m&timezone=auto");
            using var json=JsonDocument.Parse(await Client.GetStringAsync(url));
            var d=json.RootElement.GetProperty("current");
            var result=new WeatherReport(city,Math.Round(lat.Value,2),Math.Round(lon.Value,2),
                d.GetProperty("weather_code").GetInt32(),d.GetProperty("temperature_2m").GetDouble(),
                d.GetProperty("cloud_cover").GetInt32(),d.GetProperty("is_day").GetInt32()==1,DateTimeOffset.UtcNow);
            AppConfig.Set("climate_cache",JsonSerializer.Serialize(result));
            AppConfig.Flush();
            Report=result;Status="";Atmosphere.Notify();return true;
        }
        catch(Exception ex){Status="  ·  Offline or unavailable";Logger.WriteLine("Weather sync: "+ex.GetType().Name);return false;}
        finally{Gate.Release();}
    }
    internal static async Task<bool> Locate()
    {
        try
        {
            var permission=await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
            if(permission!=Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed){Status="  ·  Location denied";return false;}
            var point=(await new Windows.Devices.Geolocation.Geolocator().GetGeopositionAsync(TimeSpan.FromMinutes(15),TimeSpan.FromSeconds(12))).Coordinate.Point.Position;
            return await Sync("Device location",true,point.Latitude,point.Longitude);
        }
        catch(Exception){Status="  ·  Device location unavailable";return false;}
    }
}
