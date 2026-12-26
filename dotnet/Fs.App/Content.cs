// Fixed texts of the screens. From src/ui/content.ts: the safety notice, the weather presets and historic replays of Setup,
// the data attributions and the research references of Settings. The presets and replays are those of Fs.Scenario. Help and glossary come with their screens.
using Fs.Solver;
using Presets = Fs.Scenario.Presets;
using RatingName = Fs.Scenario.RatingName;
using Replays = Fs.Scenario.Replays;

namespace Fs.App;

public sealed record SafetyNoticeText(string Title, string Lead, IReadOnlyList<string> Points, string Accept);

/// <summary>A weather preset offered in Setup. <see cref="StartHour"/> is the local (LMST) start hour of its canonical day.</summary>
public sealed record PresetOption(string Id, string Name, string Description, double StartHour, int Month, int Day, string Rating);

/// <summary>A historic fire day offered in Setup.</summary>
public sealed record ReplayOption(string Id, string SiteId, string Date, string Name, string Description);

/// <summary>A data source and its licence. <see cref="Status"/> is null, "used", "fallback" or "not-used".</summary>
public sealed record Attribution(string Name, string Provider, string Use, string Licence, string? AttributionText = null, string? Status = null);

public sealed record Reference(string File, string Title);

public static class Content
{
    /// <summary>Bump when the safety notice wording changes, so users see and accept it again.</summary>
    public const int NOTICE_VERSION = 1;

    public static readonly SafetyNoticeText SAFETY_NOTICE = new(
        "Training aid only",
        "FireSim is an education tool for learning how bushfires behave in mountain country.",
        [
            "It is not an operational prediction. Do not use it to make decisions on a fireground.",
            "Always follow your Incident Controller, your Crew Leader and NSW RFS procedures.",
            "Models are simplified and can be wrong — especially on steep slopes, in gullies and in extreme weather, where real fires are often faster than any model.",
            "LACES first: Lookouts, Awareness, Communications, Escape routes, Safety refuges.",
        ],
        "I understand — training use only");

    public static readonly IReadOnlyList<PresetOption> WEATHER_PRESETS = Presets.PresetIds.Select(id => Presets.WeatherPresets[id])
        .Select(p => new PresetOption(p.Id, p.Name, p.Description, p.Canonical.StartLmst, p.Canonical.Month, p.Canonical.Day, Wire<RatingName>.Name(p.Chip.Rating)))
        .ToList();

    public static readonly IReadOnlyList<ReplayOption> REPLAYS = Replays.All.Select(r => new ReplayOption(r.Id, r.Site, r.Date, r.Name, r.Story)).ToList();

    public static readonly IReadOnlyList<Attribution> ATTRIBUTIONS =
    [
        new("NSW Spatial Services (elevation)", "NSW Spatial Services, Department of Customer Service",
            "Ground height for the demo sites: the NSW 5 m elevation model (NSW_5M_Elevation, which the service says is derived from stereo imagery), bundled at 10 m",
            "© Spatial Services NSW, CC BY 4.0", "© Spatial Services NSW (CC BY 4.0)", "used"),
        new("NSW Spatial Services (aerial imagery)", "NSW Spatial Services, Department of Customer Service",
            "Aerial photos of the demo sites (NSW_Imagery, a mosaic of flights from several years), display only",
            "CC BY 4.0", "© State of New South Wales (Spatial Services, a business unit of the Department of Customer Service NSW), CC BY 4.0", "used"),
        new("SRTM / AWS Terrain Tiles (Mapzen Terrarium)", "NASA / U.S. Geological Survey SRTM, tiles by Mapzen on AWS Open Data",
            "Ground height (about 30 m) outside the demo sites",
            "Public domain (NASA/USGS SRTM); tiles via AWS Open Data", "Terrain: SRTM data courtesy of the U.S. Geological Survey, tiles by Mapzen on AWS Open Data", "fallback"),
        new("Meta & World Resources Institute", "Meta and World Resources Institute (WRI)",
            "Tree canopy height and cover (High Resolution Canopy Height Maps v1, Tolan et al. 2024)",
            "CC BY 4.0", "Meta and World Resources Institute (WRI) – 2024. High Resolution Canopy Height Maps (CHM). Source imagery for CHM © 2016 Maxar (CC BY 4.0)", "used"),
        new("NSW State Vegetation Type Map (SVTM)", "NSW Department of Climate Change, Energy, the Environment and Water (DCCEEW)",
            "Vegetation formations and classes → fuel types",
            "© State of NSW and DCCEEW, CC BY 4.0", "© State of NSW and Department of Climate Change, Energy, the Environment and Water (CC BY 4.0)", "used"),
        new("NSW National Parks and Wildlife Service", "NSW National Parks and Wildlife Service (DCCEEW)",
            "Fire history (wildfires and prescribed burns)",
            "© State of NSW and DCCEEW, CC BY 4.0", "© State of NSW and Department of Climate Change, Energy, the Environment and Water (CC BY 4.0)", "used"),
        new("NSW Spatial Services (roads and fire trails)", "NSW Spatial Services",
            "Roads and tracks (Transport Theme) and RFS-classified fire trails for the Roads layer",
            "© Spatial Services NSW, CC BY 4.0", "© Spatial Services NSW", "used"),
        new("NSW Spatial Services (addresses)", "NSW Spatial Services",
            "Home address points (Geocoded Addressing Theme) for the Homes layer",
            "© Spatial Services NSW, CC BY 4.0", "© Spatial Services NSW", "used"),
        new("NSW Spatial Services (place names)", "NSW Spatial Services",
            "Place and suburb names (Features of Interest, Administrative Boundaries) to help you find your way",
            "© Spatial Services NSW, CC BY 4.0", "© Spatial Services NSW", "used"),
        new("NSW Planning (land zoning)", "NSW Department of Planning, Housing and Infrastructure",
            "Residential, village and other built-up land-use zones (ePlanning Land Zoning Map)",
            "© State of NSW and Department of Planning, Housing and Infrastructure, CC BY 4.0", "© State of NSW and Department of Planning, Housing and Infrastructure", "used"),
        new("Open-Meteo", "Open-Meteo.com",
            "Weather: forecasts from Open-Meteo's automatic 'best match' (the model it judges best for the location; the answer does not say which), past weather, the year of daily rain behind the drought index, and the historic fire days",
            "CC BY 4.0 (free for non-commercial use, which includes education)", "Weather data by Open-Meteo.com (CC BY 4.0), from national weather services and Copernicus ERA5", "used"),
        new("ECMWF IFS (through Open-Meteo)", "European Centre for Medium-Range Weather Forecasts",
            "Forecast when 'best match' fails, upper-air levels (IFS 0.25°), the 2019/20 historic fire days (historical forecasts), and, from 2017, part of the archive's default 'best match' behind the year of daily rain (IFS HRES analysis, 9 km)",
            "CC BY 4.0 (ECMWF open data)", null, "used"),
        new("NOAA GFS (through Open-Meteo)", "U.S. National Oceanic and Atmospheric Administration",
            "Upper-air levels only when the ECMWF levels are missing",
            "Public domain (U.S. Government work)", null, "fallback"),
        new("Copernicus ERA5 (through Open-Meteo)", "Copernicus Climate Change Service / ECMWF",
            "Past weather before 2016 (and later dates when the historical forecast is missing) and the 2013 historic fire days; with ERA5-Land and the ECMWF IFS analysis, part of the archive's default 'best match' behind the year of daily rain and temperature for the drought index and the usual yearly rainfall",
            "CC BY 4.0 through Open-Meteo; contains modified Copernicus Climate Change Service information", null, "used"),
        new("NSW Rural Fire Service (incidents feed)", "NSW Rural Fire Service",
            "Not used yet: the app can read the current-incidents and fire-danger feeds but does not show them",
            "© NSW RFS, information only", null, "not-used"),
        new("Geoscience Australia DEA Hotspots", "Geoscience Australia (Digital Earth Australia)",
            "Not used yet: the app can read satellite fire hotspots but does not show them",
            "CC BY 4.0", null, "not-used"),
    ];

    public static readonly IReadOnlyList<Reference> REFERENCES =
    [
        new("01-terrain-fire-behaviour.md", "Terrain and fire behaviour"),
        new("02-mountain-meteorology.md", "Mountain meteorology"),
        new("03-australian-fire-models.md", "Australian fire behaviour models"),
        new("04-fuel-moisture.md", "Fuel moisture"),
        new("05-fuel-accumulation-history.md", "Fuel accumulation and fire history"),
        new("06-embers-spotting.md", "Embers and spotting"),
        new("07-fire-atmosphere-coupling.md", "Fire–atmosphere coupling"),
        new("08-data-sources-apis.md", "Data sources and APIs"),
        new("09-mobile-tech-stack.md", "Mobile technology and field UX"),
        new("10-firefighter-education.md", "Firefighter education and safety content"),
    ];
}
