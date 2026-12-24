/**
 * Static text content: the safety notice, weather presets and historic replays offered in Setup, the Help tab's how-to
 * list and glossary, data attributions & licences and research references (About). Wording follows doc 10 §10.1: plain
 * words, "about" for numbers, never "you are safe".
 */
import { PRESET_IDS, WEATHER_PRESETS as SCENARIO_PRESETS } from '../scenario/presets';
import { REPLAYS as SCENARIO_REPLAYS } from '../scenario/replays';
import { ATTRIBUTION as RECORD_ATTRIBUTION } from '../scenario/recordKit';


/** Bump when the safety notice wording changes, so users see and accept it again. */
export const NOTICE_VERSION = 1;

export const SAFETY_NOTICE = {
  title: 'Training aid only',
  lead: 'FireSim is an education tool for learning how bushfires behave in mountain country.',
  points: [
    'It is not an operational prediction. Do not use it to make decisions on a fireground.',
    'Always follow your Incident Controller, your Crew Leader and NSW RFS procedures.',
    'Models are simplified and can be wrong — especially on steep slopes, in gullies and in extreme weather, where real fires are often faster than any model.',
    'LACES first: Lookouts, Awareness, Communications, Escape routes, Safety refuges.',
  ],
  accept: 'I understand — training use only',
};

export interface PresetOption {
  id: string;
  name: string;
  description: string;
  /** Local (LMST) start hour of the preset's canonical day (24 h). */
  startHour: number;
  /** Canonical local month (1–12) and day the preset is designed for (sun angle, curing; the FBI chip is defined there). */
  month: number;
  day: number;
  /** Rating the preset produces at its chip time, for the card chip. */
  rating: 'Moderate' | 'High' | 'Extreme' | 'Catastrophic' | 'No rating';
}

/**
 * Weather presets offered in Setup: the scenario builder's catalogue (src/scenario/presets, spec §11.3), so ids,
 * names and the rating chip always match what the builder runs.
 */
export const WEATHER_PRESETS: PresetOption[] = PRESET_IDS.map((id) => {
  const p = SCENARIO_PRESETS[id];
  return { id, name: p.name, description: p.description, startHour: p.canonical.startLmst, month: p.canonical.month, day: p.canonical.day, rating: p.chip.rating };
});

export interface ReplayOption {
  /** Replay id resolved by the scenario builder (WeatherMode { kind: 'replay' }): `<siteId>-<yyyy-mm-dd>`. */
  id: string;
  siteId: string;
  date: string;
  name: string;
  description: string;
}

/** Historic fire days with bundled hourly weather (public/replays/): the scenario builder's catalogue (§11.4). */
export const REPLAYS: ReplayOption[] = SCENARIO_REPLAYS.map((r) => ({ id: r.id, siteId: r.site, date: r.date, name: r.name, description: r.story }));

/** One line of the Help tab's "How to use" list: a bold label and what to do. */
export interface HelpStep {
  label: string;
  text: string;
}

/** The Help tab's "How to use" list, in the order shown (the dock's Help tab draws it; the words of the icons are in the glossary). */
export const HELP_STEPS: readonly HelpStep[] = [
  {
    label: 'Tools',
    text: 'the Tools button at the bottom of the map opens Why here?, Fire, Fuel, Wind direction, Layers, What if and Air slices. Tap the map for “Why here?” without choosing anything. Tap an icon to ask about it: the panel then starts with the icon as drawn on the map and its name, and the ring jumps onto it. Tap the ground beside an icon and there is no icon row. The words of the icons are in the Glossary, under Map icons.',
  },
  { label: 'Fire', text: 'tap the map (or use the crosshair) to mark where the fire is; draw a line for a fire edge.' },
  { label: 'Play', text: 'press the blue Play button and pick a speed on the chip beside it; drag or tap the timeline to jump to any time.' },
  {
    label: 'If it runs slowly',
    text: 'when the simulation cannot keep up with your playback speed, a small gauge button appears at the right end of the timeline. Tap it to see why and what you can do. It never changes the result.',
  },
  {
    label: 'Moving around the map',
    text: 'drag with one finger to slide the map along, like grabbing a paper map. The spot you touch stays under your finger. Far away, near the horizon, each pixel covers a lot of country, so the map moves fast when you slide there. Put two fingers on it and move them together: sideways turns the view (drag to the right and the camera turns anticlockwise seen from above, so the map seems to turn clockwise under your fingers), up or down tilts it, or pinch to zoom. You can pinch and turn in one movement. At eye level you cannot slide: one finger turns your head. While “Draw a line” (Fire) or “Paint” (Fuel) is on, one finger draws and the map stays still; switch back to tapping to move the map again. With a mouse: left button slides, right button turns, wheel zooms.',
  },
  { label: 'Map buttons', text: 'the round buttons on the side open the layers, change the camera (top, 3-D, eye level, zoom) and turn the map north up.' },
  { label: 'Insights', text: 'new cards never pop up; a number on the Insights tab tells you how many are waiting.' },
  { label: 'Fuel', text: 'tell the model what you see on the ground: more litter, a road, wetter ground.' },
  {
    label: 'Wind direction',
    text: 'open Tools, then Wind direction, to turn the wind of the whole map. Drag the arrow on the dial to where the wind should come from, choose when the turn starts (Now, In 10 min, In 30 min, In 1 h or At a time, a clock time at or after the time you are looking at) and press the button, for example “Turn wind to SW”. The turn starts at that time and takes 15 minutes to reach the new direction, the short way round. Then the wind holds that direction until your next change, so the forecast’s later wind changes no longer apply. The wind speed stays as forecast, and the whole column of air turns, near the ground and high up. If the dial is already on the wind the button says “Hold wind from NW”: it keeps that direction and drops the forecast’s later changes. Unlike the wind marks and the air slices, a change alters the simulation: it is computed again from that time, and if you are looking at an earlier time the panel says so. A change of yours gets a wind change card of its own and, while it is still ahead, a Dead man zone of its own. Both say Watch out and never Danger, so they never pause the run, and the timeline marks the change. Each change is listed with a bin button, and Remove takes it away as if you had never made it. The simulation is computed again from when you made it, so its cards and its zone go too. “Back to the forecast”, under the list, takes away every change you made in one press. The last minute of a scenario takes no change. On the 3-D settings the wind near the ground can lag a little behind a big turn, during it and for a few minutes after. A local wind reading from the belt kit (Setup, online only) keeps its own direction near its place, stays when you go back to the forecast, and is listed under “Wind readings” with its own Remove. The Glossary has more under Wind direction (tool).',
  },
  {
    label: 'Layers',
    text: 'choose the map type, switch roads, fire trails, homes, residential areas, names and trees on or off one by one, or colour the ground by one measurement (a heat map). After dark, Night lighting (under Map type) can light the ground, trees and roads so the terrain stays easy to read. Under Wind and air, “Arrows and flow lines” draws the wind on the map at a Wind height you choose: What the fire feels, or from 10 m to 2 km above the ground. What the fire feels is the wind the fire model uses, in cells of about 60 m, and it is the first choice at the start. You get arrows from far away and flow lines when you zoom in (the Glossary says what each zoom shows). It is off until you switch it on, and it is separate from the moving Wind streaks, but at the closest zoom both (the Wind streaks set to “Near the ground”) draw the same detailed streaks. There the streaks ride on the tree tops, bend round trees and ridges in smooth curves, and curl into eddies. After a minute without a touch the view holds still to save battery, and any touch starts it again. A running simulation never lets it hold still. With the arrows on, “Colour the map by speed”, under the Wind height chips, colours the ground by the wind speed at that height. It needs a fire marked. If the phone is set to reduce motion, the Wind streaks and the trees stand still too. While either is on, a small “Wind detail” button at the bottom left of the map shows how detailed the wind is at this zoom: four dots, one filled for each step reached. Tap it to read which step you are at and what holds it back; it is not shown for the Wind speed map on its own. Tap (i) on a row to learn what it shows and where the data come from. Your choices are remembered.',
  },
  { label: 'What if', text: 'switch physics on or off and compare.' },
  {
    label: 'Air slices',
    text: 'open Tools, then Air slices, for a side view of the air along a line. Tap “Set start (A)”, slide the map until the cross is over the spot and tap “Place A here”, then do the same for the end (B). Or open Presets and tap “Along the wind”, “Across the wind”, “Up the slope” or “Me to fire”. Tap or drag on the picture to read the air at that point, and use the chips to colour it by Speed, Along, Up/down, Across, Temp or Smoke. It works on every run: on the fast model it shows the diagnosed wind, and Temp and Smoke wait for the 3-D atmosphere. Then a “Use the 3-D atmosphere” button sits right under the chips, and the reasons are further down, under the controls. A line you place is recorded as the run plays, and a preset is not (see Record a line). The tool has a second tab, Map view, for the wind arrows and flow lines (see the Glossary). “Turn off the slice”, the last button on either tab, takes the line, the curtain and any recording away in one press and keeps the tool open for a new line. Back drops a line you are placing first, then closes the tool, and closing the tool leaves the slice as it is. It only reads the air and never changes the fire.',
  },
  {
    label: 'Record a line',
    text: 'place a line with Air slices (“Set start (A)” and “Set end (B)”), or pick a preset and press “Keep this line”, which fixes it where it is now, because a preset follows the wind and the fire and so is not recorded. From the next picture the simulation makes, the side view keeps the air along that line. Play, then drag the timeline back: where the time shown falls inside the recording, the footer says “recorded air from” and a time, and the status line under the controls says how far the recording goes, for example “Recorded from 11:30 to 12:40 (every picture kept).” The recording starts with the first picture made after you placed or kept the line, which can be ahead of the time shown (the simulation computes ahead of the picture), and an earlier time uses the history’s saved air as before. If a long run fills the recording’s memory, it keeps every second picture and the status line says “about every 2 min”. “Clear recording” empties it. Moving or swapping the line, switching the slice off in Layers or with “Turn off the slice”, or starting a new scenario drops all of it. Editing the run at a time inside it drops the part after the edit, which is recorded again as the run is computed again. It only reads the air and never changes the fire.',
  },
  { label: 'Where am I', text: '“Why here?” also names the nearest road and fire trail, how many homes are close and what the ground is like.' },
  { label: 'Data', text: 'the line at the bottom of the map credits the data you see; tap it (or open the menu) for the size, source and date of every data set.' },
  { label: 'How it works', text: 'the menu also has “How this simulation works”: what is 2-D and what is 3-D, how fine the grids are and how often they are updated.' },
  {
    label: 'Statistics',
    text: 'the menu has “Simulation debug statistics”, directly under Settings: how fast the simulation computes on this phone, where the time goes, memory and what this phone can do. Under What this phone can do, “Run the speed test” measures this phone for about 2 seconds and compares it with the computer the app was built on, called the build machine. It is off while a run plays, and it never changes a result. “Copy as text” copies the page to paste into a message. Nothing is sent anywhere.',
  },
  {
    label: 'Desktop engine',
    text: 'when a computer runs the FireSim desktop program and you open the page it serves, Setup has an Engine row under Run: This device or Desktop. This device is the default and needs no network. Desktop runs the same simulation on the computer, and this device only draws it. Open the link the program prints, which carries the code, or type the code the desktop shows. In the Android app there is no page to open: type the desktop’s address and the code instead. With Desktop chosen, a Desktop detail row offers finer fire cells, labelled “Finer grid, results differ, not validated”. If the connection is lost, the last picture stays and the error chip offers “Continue on this device”, which runs the same scenario again here, from the start. The desktop engine keeps a spare engine ready on this device for that, so the page must have been loaded from the desktop while it was up. The Glossary has the rest, under Desktop engine.',
  },
  {
    label: 'Settings',
    text: 'open it from the menu. Performance and Picture quality set how much the phone computes and how much the 3-D picture draws; both apply to the next model you build.',
  },
  { label: 'Back', text: 'the Back button closes the open menu, panel or screen first; the simulation keeps running while you read.' },
];

export interface GlossaryEntry {
  term: string;
  short?: string;
  body: string;
  /** A short list under the body, one line per name (the words of the map icons). */
  items?: readonly { name: string; text: string }[];
}

export const GLOSSARY: GlossaryEntry[] = [
  {
    term: 'ROS',
    short: 'Rate of spread',
    body: 'How fast the fire edge moves, usually in km/h or m/h. The head (front) is fastest, the flanks slower, the back slowest. Walking uphill on a 20° track is only about 1.4 km/h, so you cannot outrun a fire uphill.',
  },
  {
    term: 'FFDI',
    short: 'McArthur Forest Fire Danger Index',
    body: 'A number from temperature, humidity, wind and drought (drought factor 0–10). About 12 = moderate, 24 = high, 50 = extreme, 100 = catastrophic. It assumes flat ground, so slopes can make the same weather far worse.',
  },
  {
    term: 'Fire Danger Rating (AFDRS)',
    body: 'The public rating since 2022: Moderate, High, Extreme, Catastrophic. It is calculated for broad districts and fuel types, not for your slope or gully.',
  },
  {
    term: 'Dead fine fuel moisture',
    short: 'Litter moisture',
    body: 'Water content of dead leaves, twigs and bark thinner than 6 mm, as % of dry weight. It follows the air within an hour. Below about 6 % embers catch easily; above about 20 % fire struggles.',
  },
  {
    term: 'Slope effect',
    body: 'Uphill, flames lean onto the fuel ahead and pre-heat it, so the fire roughly doubles its speed every 10° of slope. Downhill it slows, but not below about half its flat-ground speed.',
  },
  {
    term: 'Flame attachment / eruptive fire',
    body: 'On slopes steeper than about 24°, and in gullies and chimneys, the flames can lie down along the ground and the fire can accelerate suddenly without any change in the weather. Classic cause of burnovers.',
  },
  {
    term: 'VLS',
    short: 'Vorticity-driven lateral spread',
    body: 'Strong wind over a steep lee slope creates a spinning eddy. Fire caught in it runs sideways along the slope, across the wind, and throws embers far downwind. Seen in the 2003 Canberra fires.',
  },
  {
    term: 'Anabatic wind',
    body: 'Upslope and up-valley breeze on sunny days, driven by sun-heated slopes. It adds to the uphill push on a fire from late morning.',
  },
  {
    term: 'Katabatic wind',
    body: 'Downslope and down-valley drainage of cold air at night and in shade. Fires back down gullies, and smoke sinks and pools in valleys.',
  },
  {
    term: 'Inversion',
    body: 'A layer where temperature increases with height, usually overnight. It traps smoke and holds fire activity down until the morning sun breaks it. Then winds from above can reach the fire within minutes.',
  },
  {
    term: 'Thermal belt',
    body: 'A band on the middle of mountain slopes that stays warmer and drier at night, above the cold air pooled in the valley. Fire keeps burning there when the valley floor goes quiet.',
  },
  {
    term: 'Wind change',
    body: 'A sudden swing in wind direction, typically a SW change after hot NW winds. The long flank of the fire becomes a wide head fire. A wind change was the main factor in many Australian firefighter entrapments. Tools has a Wind direction tool that turns the wind yourself (see Wind direction (tool)), and a change you make gets a wind change card of its own.',
  },
  {
    term: 'Wind direction (tool)',
    short: 'Turn the wind of the whole map',
    body: 'In Tools. It turns the wind of the whole map, not of one place. Drag the arrow on the dial to where the wind should come from (the dial opens on the wind as it is now), choose when the turn starts, Now, In 10 min, In 30 min, In 1 h or At a time, and press the button, for example “Turn wind to SW”. A time you type is a clock time of the scenario, at or after the time you are looking at, and a change cannot start in the last minute of a scenario. The turn starts at that time and takes 15 minutes to reach the new direction, the short way round and easing in and out. Then the wind holds that direction until your next change, so the forecast’s later wind changes no longer apply, and the Weather tab says “You changed the wind direction, so the forecast’s later wind changes no longer apply.” The wind speed stays as forecast, and the whole column of air turns, near the ground and high up. If the dial is already on the wind the button says “Hold wind from NW” and keeps that direction without turning it. Unlike the air slices and the wind marks, this changes the simulation: it is computed again from that time, and if you are looking at an earlier time the panel says “You are viewing 14:10. Applying re-runs the simulation from then.” The same changes always give the same result. Each change is listed under “Your wind changes” with a bin button: Remove takes it away as if you had never made it, and the simulation is computed again from when you made it, so its cards and its zone go too. “Back to the forecast”, under the list, takes away every change you made in one press, and the simulation is computed again from when you made the first one. On the fast model the fire’s wind follows the turn closely. On the 3-D settings the wind near the ground can lag a little behind it, during a big turn and for a few minutes after. A local wind reading from the belt kit (Setup, online only) keeps its own direction near its place when the wind is turned; it is listed under “Wind readings”, and Remove stops it from then on. Readings stay when you go back to the forecast. A change of yours gets a wind change card of its own, “Your wind change: this flank becomes the head”, from when you make it. While the change is still ahead, and at most an hour away, it also gets a Dead man zone. Both say Watch out and never Danger, so they never pause the run. From when you make a change, the forecast’s wind changes that it replaces raise no cards and no zone, and cards raised before that stay in the list as history.',
  },
  {
    term: 'Dead man zone',
    body: 'The ground next to the fire that would burn within about 5 minutes after a wind change (Cheney et al. 2001). It can be under 100 m or well over 1 km wide. Get into the black or a refuge before the change. It can also come from a wind change you made yourself, with two limits: it assumes the whole new wind at once, while your turn takes 15 minutes, so the first minutes reach less than the zone shows, and it is shown only while your change is ahead, at most an hour away.',
  },
  {
    term: 'Spotting',
    body: 'Burning bark and leaves (embers) carried ahead of the fire start new spot fires. Stringybark is the worst source. Spot fires below the main fire run uphill to meet it.',
  },
  {
    term: 'Junction zone',
    body: 'Where two fire edges meet at a narrow angle (e.g. a back burn and the main fire). The meeting point can move several times faster than either fire. Stay out of the “V”.',
  },
  {
    term: 'Byram convective number',
    body: 'Compares the fire’s heat with the wind’s power. Below about 2 the wind drives the fire; above about 10 the fire’s own plume dominates and near-fire winds stop following the forecast.',
  },
  {
    term: 'PyroCb',
    short: 'Pyrocumulonimbus',
    body: 'A thunderstorm made by the fire’s own plume. It brings erratic strong winds, lightning and long-range spotting. Watch for a capped, towering column and sudden calm.',
  },
  {
    term: 'Back burn',
    body: 'Fire lit deliberately from a control line to remove fuel ahead of the main fire. Needs the right weather, an anchor and a plan for the wind change; can create junction zones.',
  },
  {
    term: 'LACES',
    body: 'Lookouts, Awareness, Communications, Escape routes, Safety refuges: the Australian fireground safety system. A refuge needs clearance of at least 4× the flame height, and more on slopes or in wind.',
  },
  {
    term: 'Intensity',
    short: 'Byram fireline intensity (kW/m)',
    body: 'Energy released per metre of fire edge. Under about 500 kW/m crews can usually attack a forest fire. Above that it is too intense for direct attack, and parallel attack is recommended; above about 2,000 kW/m, indirect attack (NSW RFS table for forest, 2014). Above 10,000 kW/m crown fire is likely.',
  },
  {
    term: 'Fuel hazard',
    body: 'Scores (low → extreme) for surface litter, near-surface grass and low shrubs, elevated shrubs and bark (Overall Fuel Hazard Assessment Guide). They drive spread rate and flame height in the Vesta model.',
  },
  {
    term: 'Time since fire',
    body: 'Fuel re-accumulates over about 10–20 years after a fire or hazard-reduction burn. Recently burnt ground slows a fire and is a better anchor, but only for a few years.',
  },
  {
    term: 'Layer',
    short: 'One kind of information on the map',
    body: 'Roads, fire trails, homes, residential areas, place names, trees, shrubs, wind streaks, wind arrows and flow lines, flames, smoke or a heat map. Each one switches on or off on its own in the Layers panel, and its (i) button says what it shows, why it matters and where the data come from.',
  },
  {
    term: 'Heat map',
    short: 'The ground coloured by one measurement',
    body: 'Cool colours (blue, green) mean little and warm colours (orange, red) mean a lot, for example of slope, fuel hazard or how fast the fire runs. One heat map shows at a time; “Show on its own” hides the photo and the trees so the colours are easy to read.',
  },
  {
    term: 'Night lighting',
    short: 'How the map is lit after dark',
    body: 'In Layers, under Map type. Realistic follows the clock: the ground goes dark at night, as it would, and a fire’s glow stands out. Brighter and Daylight light the ground, trees and roads after dark from a fixed sun in the north-west, so slopes, ridges and roads stay easy to read; Daylight is the brightest. They fade in around sunset, and by day nothing changes. The sky, the stars and the fire’s glow still follow the clock. It only changes how the map is drawn, never the fire. It applies at once, is remembered for next time, and “Reset layers” puts it back to Realistic.',
  },
  {
    term: 'Map icons',
    short: 'What the icons on the map mean',
    body: 'Tap an icon with the Why here? tool (the one the map uses while no other tool is open) and the panel starts with a row that shows the icon as drawn on the map, its name and a line of detail. Tap the ground beside it and there is no such row, so you can tell what your tap took. A tap within about 22 px of an icon’s centre counts. When icons overlap, the nearest one wins and the row says how many more are there: zoom in to tell them apart.',
    items: [
      { name: 'You are here', text: 'A blue dot with a white ring: your phone’s position. It is not drawn at eye level.' },
      { name: 'Ignition point, line or area', text: 'A red pin with a flame: a fire or a back-burn you marked, and the time it was lit. For a line or an area the pin is at its first point.' },
      { name: 'Spot fire', text: 'An orange disc with a flame: a fire started by an ember, with when it started and how far ahead of the front it is, or a spot fire you marked.' },
      { name: 'Danger', text: 'A red octagon with an exclamation mark: the most serious kind of insight card. The row gives the kind, for example Danger: Uphill run, and the card’s title.' },
      { name: 'Watch out', text: 'An amber triangle with an exclamation mark: an insight card that asks for attention. The row gives the kind and the card’s title.' },
      { name: 'Insight', text: 'A blue circle with an i: an insight card that explains something the fire is doing. The row gives the kind and the card’s title. The Insight markers layer draws all three.' },
      { name: 'Home', text: 'A small house, or a dot when far away: one marker per address. A home can be tapped only while the Homes layer is on, and not when a hill hides it.' },
    ],
  },
  {
    term: 'Data set',
    short: 'One source the model is built from',
    body: 'For example the ground height, the vegetation map or the weather forecast. The Data sets screen (main menu) lists each one with its size, who provides it, how fine it is, how old it is and where it came from.',
  },
  {
    term: 'Bundled, live, saved, estimated',
    short: 'Where a data set came from',
    body: 'Bundled data ship inside the app, so they work with no signal. Live data were downloaded while the model was built. Saved data are a copy the phone kept from an earlier download. Estimated data were worked out or made up by the app because the real ones were not available.',
  },
  {
    term: 'Resolution',
    short: 'How fine the data are',
    body: 'A 30 m grid keeps one value for every 30 m by 30 m square. Finer data show smaller gullies and ridges, but take more time and memory.',
  },
  {
    term: '2-D and 3-D',
    short: 'What the model works out in each',
    body: 'The fire spreads in 2-D, along the ground. Embers are tracked in 3-D. The air above is stepped through time in 3-D on the standard and high settings. The fast one has no time-stepped air: it fits the forecast wind to the terrain (the diagnosed wind) and the fire feels a 2-D surface wind built from it, so the fire comes out a little different. Auto, the usual choice, uses the 3-D air unless a short timing test when the run starts finds this phone far too slow for it. “How this simulation works” in the main menu shows what your run is using and why.',
  },
  {
    term: 'Picture quality',
    short: 'How much the 3-D picture draws',
    body: 'In Settings, under Simulation: Auto, Low, Medium or High. A higher choice draws more terrain, trees and rock detail on cliffs, and needs more memory. Auto picks from this phone’s cores and memory, and picks High when Performance is set to Detail. The picture still lowers its own resolution if the frame rate stays under 30. If High is chosen on a phone that looks like a Low device, a line under the choice warns that it may run slowly or close the app. It applies to the next model you build, and it never changes the fire. The Simulation debug statistics say which one is in use and why.',
  },
  {
    term: 'Cliffs and rock',
    short: 'How cliff faces are drawn',
    body: 'In the 3-D view, cliff faces are drawn steeper than the data and show ledges, joints, stains and scree. The simulation, the slope overlay and every number use the data as received. The ground height data shows a cliff as a steep slope rather than a sheer wall, so the view steepens very steep ground into a rock wall, lights it from that ground and adds ledges that catch the light, vertical joints, dark bands under overhangs, water stains, loose scree below a face and bare rock along the top. Trees are left off bare faces. It is always on, and there is no setting to turn it off. How much rock detail is drawn follows Picture quality: High draws all six kinds, Medium four and Low three. A face under about 60 m high still reads as a steep bank, because the picture is too coarse to show it as a wall. It only changes how the ground is drawn, never the fire.',
  },
  {
    term: 'Why is it slow?',
    short: 'The gauge button at the end of the timeline',
    body: 'When you play faster than this phone can compute, playback has to wait for the simulation. A small gauge button then appears at the right end of the timeline, with a faint outline while the simulation is falling behind and a thicker ring once playback is waiting. It never opens by itself: tap it to see what you asked for, what this phone is computing, where the time goes and what you can do, such as playing at a slower speed or switching to the fast model (the fire is computed again from the last checkpoint, up to half an hour of fire ago, and comes out a little different). It never changes the result: the same choices give the same fire at any speed, it only takes longer to appear. Playing slower is what helps. Pausing stops the simulation too. There is no button at Max speed, because Max asks for no particular speed. “All the numbers” on the sheet opens the Simulation debug statistics.',
  },
  {
    term: 'Simulation debug statistics',
    short: 'Speed, memory and what this phone can do',
    body: 'A page of measurements for anyone who wants to see how the simulation is doing on this phone: how fast it computes and how that changed, where the time goes, memory, the picture’s frame rate and what this phone can do. Open the main menu and tap Simulation debug statistics, directly under Settings (it is also in Settings, under Data and transparency, and in Setup, where the phone facts work before any run). Tap “Copy as text” to copy the whole page, ready to paste into a message. Nothing is sent anywhere: the copy has no coordinates and no identifiers, and a place you chose yourself is only called a custom place. The numbers are measured on this phone and update every second while the page is open. Where a phone’s browser hides its model or Android version, the page says “Hidden by the WebView” instead of guessing. Under What this phone can do there is a speed test (see Speed test).',
  },
  {
    term: 'Speed test',
    short: 'A 2 second measurement of this phone',
    body: 'A button, “Run the speed test”, under What this phone can do in the Simulation debug statistics. It runs two small fixed jobs for about 2 seconds, off the main thread: an air kernel, a stencil like the air model’s over 45 by 45 by 20 cells, and a memory copy of 16 MiB. The result says how many million cell updates a second and how many GB a second this phone made, and how many times slower or faster each is than the same jobs on the computer the app was built on, the build machine, with the version of the test and the time. The jobs never change, so two phones can be compared before any run. It is one short test on one thread: heat and other apps change it, so run it twice. It does not predict a run, and the simulation’s own measured speed is the better number once a run exists. The button is off, with the reason beside it, while a run plays or the simulation is computing and while the app is in the background; closing the page stops a test that is running. The result lives only on that page and in the text you copy: the test never changes a result, and nothing in the simulation, in Auto or in the speed button of the timeline reads it.',
  },
  {
    term: 'Desktop engine',
    short: 'Running the simulation on a computer instead of this device',
    body: 'An option on a page that a FireSim desktop program serves, whether in the computer’s own browser or in a phone’s browser on the same network. On Setup, under Run, the Engine row then offers This device or Desktop. This device is the default. It runs the simulation on the device itself, needs no network and works as it always did; in the browser, a page that no desktop serves has no Engine row at all, and nothing about this device changes. The Android app is served by no desktop and always has the row: you type the desktop’s address there. Desktop runs the same simulation code on the desktop’s processor, and the device only draws what comes back. A run is that program’s result. It is not guaranteed to be identical to a phone’s run of the same scenario, because a different JavaScript engine or version may round differently. While a run computes on the desktop the map says “Running on the desktop”, and the Simulation debug statistics have a row, Engine runs on, with the desktop’s name, its cores, its Node version and how long a message takes to go there and back. Choosing Desktop is opt in. It uses the local network only, and the link is protected by the code the desktop shows. The code comes in the link you open, after #code=, is taken out of the address at once, is never stored and is forgotten when the page closes; you can type it into the box on Setup instead. Nothing is sent anywhere else. The link is not encrypted (there is no TLS), so use it only on a network you trust. The choice is not remembered: each time the page opens it starts on This device, unless the link brought a code. If the connection is lost, nothing switches by itself. The last picture stays, and the error chip says “The desktop connection closed.” “Continue on this device” in the chip then runs the same scenario again on this device’s own engine, from the start, with the fires and changes you marked. Nothing the desktop computed is carried over, because the two engines cannot hand a run to each other. The button says “Starting on this device…” while this device sets the run up, and the desktop’s link is given up only when this device has started: if it cannot, the chip says “This device could not start the run. Tap to try again.” and the same button tries again. For this to work with the desktop gone, a page the desktop serves keeps a spare engine of this device ready, made when the link opens, and loads a few screens in advance; so the page must have been loaded from the desktop while it was up. A wrong code is a different message, next to the code box, and nothing is built. After several wrong codes the desktop waits about a minute before it takes another, even the right one, and says so in other words (“The desktop is waiting before it takes another code. Try again in about a minute.”). The Android app has no desktop page to open. There the Engine row offers “Desktop (another computer)” with two boxes: the desktop’s address, for example 192.168.1.20 (the port is 4300 unless the desktop was started with another), and the code. The desktop must be started with --lan and --allow-app, and the phone must be on the same network. The app remembers the address and never the code, asks nothing until you build with Desktop chosen, and then connects only to the address you typed. That link is plain http and ws, not encrypted. To allow it, the Android app permits unencrypted connections to any address, though it opens only the one you typed. Choosing Desktop also shows the Desktop detail row (see Desktop detail).',
  },
  {
    term: 'Desktop detail',
    short: 'Finer fire cells, offered only when the desktop runs the simulation',
    body: 'A choice on Setup, under the Engine row, that is there only when Desktop is the engine. Standard is what the app always does: fire cells of 30 m (20 m with Detailed, up to 6 km). Finer uses 20 m cells and Finest uses 10 m cells, at any area up to 9 km, and both allow up to 8,000 embers. The 3-D air stays your choice in Settings. Finer cells cost more: about 2 times the work at 20 m and about 9 times at 10 m, and one picture of a 10 m run over 6 km is about 16 MB (one study on one computer; once a run is going, the statistics show the desktop’s own measured speed). Finer cells do not make the model more accurate. The spread formulas were set against 20 m and 30 m cells, so a finer grid is a different setting and gives different results. In one scenario (Katoomba, 4 hours) the burnt area was 2,483 ha at 30 m and 2,738 ha at 10 m, and 1,002 and 1,520 ha with embers off. Nothing says which is closer to a real fire. So every place a result is shown says “Finer grid, results differ, not validated”: the label on the map, the statistics, How sure are we? and the copied text. Compare runs made with the same detail. The choice is for this page load only, and a run keeps the detail it was built with. If this page cannot keep the pictures of a finer grid over the area you chose, Build says so and builds nothing; it never lowers the detail for you. If the connection is lost and this device cannot run that grid by itself, the chip offers “Set up at the standard detail” in place of “Continue on this device”, and you choose.',
  },
  {
    term: 'Air slices',
    short: 'A side view of the air along a line',
    body: 'In Tools. It cuts the air along a line you choose and shows it from the side, with height up the picture and distance along the line from A on the left to B on the right. Set A and B with the cross, or open Presets: “Along the wind”, “Across the wind”, “Up the slope” (A downhill, B uphill) or “Me to fire”, which needs your position inside the model area. A preset is a line through the fire, or through the middle of the map when there is no fire yet, about 3 km each way, and it follows the wind and the fire while the run plays. Placing a line also switches on the same slice in the 3-D view, as a curtain standing over the map. The chips colour the slice by Speed, Along, Up/down, Across, Temp or Smoke. The four wind chips work on every run, and Temp and Smoke need the 3-D atmosphere. A line you place with A and B is recorded as the run plays, so the side view can show the air of the time you look at. A preset follows the wind and the fire, so it is not recorded unless you press “Keep this line”, which fixes it where it is now. “Clear recording” empties the recording, and moving the line, switching the slice off in Layers or starting a new scenario clears it too (see Air from). “Turn off the slice” takes the line, the curtain and any recording away in one press and leaves the tool open; switching the slice off in Layers instead keeps the line, and opening the tool brings it back. Closing the tool leaves the slice as it is. The tool has a second tab for the wind arrows and flow lines (see Map view). It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Side view',
    short: 'The air along a line, seen from the side',
    body: 'The picture in the Side view tab of the Air slices tool. A is always at the left and B at the right. Heights are metres above sea level, drawn at true scale times the Vertical exaggeration set in Layers; a tag on the height axis says “True scale” or, for example, “Height ×1.5”, and if the picture has to be squeezed to fit, it says the scale really drawn. The filled ground is the 10 m terrain data. The dashed line is the ground as the model itself sees it, which is smoother, so cliffs it smooths away show only in the filled ground. Streaks drift with the air in the plane of the slice, so the flow over a ridge and any rising or sinking air can be seen moving; if the phone is set to reduce motion, still arrows are drawn instead. The picture follows playback. Its footer says what kind of air it shows, how fine the model grid is and when the air is from, and “recorded air from” when the air comes from a recording of the line.',
  },
  {
    term: 'Diagnosed wind',
    short: 'The fast model’s wind, fitted to the terrain',
    body: 'What the fast model has in place of time-stepped 3-D air. It takes the forecast wind and fits it to the terrain, the way hills bend, funnel and slow it, once for each weather record and blended in time between two of them. So it shows terrain effects only: no fire plume, no cold air draining down the valleys, no sun-driven slope winds, no temperature and no smoke, and at night or in a valley the wind near the ground can be quite different. The Air slices tool and the wind speed map work with it and say so: the footer reads “Diagnosed wind: terrain effects only”. So do the arrows and flow lines, whose caption says “Diagnosed wind: terrain effects only, no plume.” The 3-D atmosphere adds the rest. “Use the 3-D atmosphere”, in Layers or in Air slices, switches a run over; it is computed again from the last checkpoint, up to half an hour of fire ago. A recording of a line carries on across the switch: the pictures from before that checkpoint stay as they were, and each picture keeps its own kind of air.',
  },
  {
    term: 'Air from',
    short: 'How old the air in a slice is',
    body: 'The footer of the side view says when the air it shows was made, for example “air from 11:25”. That is the simulation’s own clock, the one on the screen, not the time of day on your phone. The air is saved about every 5 minutes, so the picture you are looking at is put together from the nearest saved air at or before its time, and the air can be up to about 5 minutes older than the fire you see, while the run plays as well as when you jump back. Without a recording, only the newest picture of the run has air made at its own time. Past 90 seconds the footer says how much older, for example “air from 11:25 (4 min before the time shown)”. A line you placed with A and B is recorded as the run plays. Where the time shown falls inside the recording, the footer says “recorded air from 11:25” instead, and that air is no older than about the spacing the status line gives (with every picture kept, it is the air of the nearest picture at or before the time shown). The recording starts with the first picture the simulation made after you placed the line, which can be ahead of the time shown, and an earlier time uses the saved air as above. If a long run fills the recording’s memory it keeps every second picture, and the status line says “about every 2 min”.',
  },
  {
    term: 'Model cells',
    short: 'The blocks the air model really uses',
    body: 'The air model keeps one value for each block of a grid (the footer gives the width of a block) and for each layer above the ground. The side view normally draws the air smoothed between them, which looks finer than the model is. Turn on “Show model cells” to draw one block for each cell the line passes through, with the model’s own value in it and nothing blended. What happens inside a block is not known to the model.',
  },
  {
    term: 'Probe',
    short: 'Reading the air at one point',
    body: 'Tap or drag on the side view and a line of words says what the air is doing at that point, for example “Wind about 32 km/h from the north-west, along the line 28 km/h towards B, up 1.4 m/s, 60 m above ground, 3 K warmer than average”. A pin on the map shows where along the line the point is. K is a kelvin: a difference of 3 K is a difference of 3 degrees Celsius. “Average” means the average of the slice at that height: the model’s air along the line that lies at about the same height above sea level. With the picture selected, the arrow keys move the probe and Escape clears it, and so does the small X button beside the words. Points inside the ground, below the model’s own ground or above its top get a short sentence that says so instead. The temperature part is only there on the 3-D atmosphere.',
  },
  {
    term: 'Along and across',
    short: 'Two ways to split the wind in a slice',
    body: 'The Along and Across chips split the sideways wind into the part that runs with the line and the part that crosses it. Along is positive towards B and negative towards A. Across is positive towards the right of someone walking from A to B and negative towards the left. Both use one pair of colours, purple towards A or the left and green towards B or the right, with a pale middle where there is no wind in that direction. Up/down is the third part: air rising (warm colours) or sinking (cool colours), in metres per second. Speed is the sideways wind speed whichever way it blows, and does not count air going up or down. The wind is always named by where it comes from.',
  },
  {
    term: 'Wind speed map',
    short: 'The ground coloured by wind speed',
    body: 'A heat map in Layers, under Fire and weather: the wind 10 m above the ground, place by place, in km/h, as the air model gives it. It works on the 3-D atmosphere and on the fast model too. On the fast model it shows the diagnosed wind, the forecast wind fitted to the terrain, without the night-time, slope-wind and fire effects that the fast model adds for the fire itself. It is not always the wind the fire feels. On a windy day or night the two agree closely, but on a calm night they can differ a lot, on both the fast model and the 3-D atmosphere: in places the fire feels much less wind than the map shows, and in others much more. Like the other fire and weather maps it needs a fire marked first. The arrows and flow lines at the 10 m Wind height draw this same wind, as arrows and not as colours on the ground, and they do not need a fire (see Arrows and flow lines). While Arrows and flow lines is on, the map follows the Wind height you chose for them, from What the fire feels to 2 km, and its row and its legend say which wind it is (see Colour the map by speed). With the arrows off it is the 10 m map, as before.',
  },
  {
    term: 'Colour the map by speed',
    short: 'The Wind speed map at the Wind height you chose',
    body: 'A chip under the Wind height chips, in Layers and in the Map view of Air slices, shown while Arrows and flow lines is on. Press it and the ground is coloured by wind speed at the Wind height you chose, as the Wind speed map does; press it again to turn the map off. It is the same thing as the Wind speed row under Heat maps, so only one heat map shows at a time, and it needs a fire marked first: until then the chip is greyed and the line under the chips says why. The colours are the map’s own, from cool (calm) to warm (strong), up to 60 km/h for What the fire feels and from 10 m to 100 m, and up to 90 km/h from 300 m, where the wind is stronger. The legend card names the wind, for example “Wind speed at 100 m”, and for What the fire feels it says the cells are about 60 m. The arrows keep their own colours on top of the map. If a picture has no 3-D wind at that height, for example one the history thinned out, the map is empty and the legend says “No wind data at 300 m in this picture”. It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Wind the fire feels',
    short: 'The fire model’s own wind, in cells of about 60 m',
    body: 'The first Wind height chip, “What the fire feels”, and the one the app starts with. It draws the wind that the fire model is given in each cell, not the air model’s wind 10 m above open ground. It includes slope flow (air running up or down a slope), the eddies in the lee of ridges and the fire’s own effect on the wind, so near a fire it can look very different from the 10 m wind. The cells are about 60 m wide: the model’s 20 m or 30 m cells are averaged in blocks, and every picture of the run carries one. It is not a measurement. On the fast model it is refitted once a minute, so two pictures a few seconds apart can show the same wind. On a calm night much of it is air draining downhill, where the 10 m wind is near zero. A picture you jump back to shows the wind of the nearest saved moment at or before it, up to about 5 minutes older, and the caption says which. It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Arrows and flow lines',
    short: 'The wind drawn on the map',
    body: 'In Layers, under Wind and air, the switch “Arrows and flow lines” draws the wind on the map at a height you choose (see Wind height). It is off until you switch it on, and it is separate from the moving Wind streaks, so you can have either or both. How much is drawn follows your zoom, counted by how many screen pixels one cell of the wind model covers (see Model cells). Zoomed out so far that a cell is under about 4 px, nothing is drawn. From about 4 px a cell you get straight arrows, from about 12 px the arrows are closer together, from about 32 px they become curved flow lines with arrowheads, and from about 90 px the picture changes to detailed streaks (see Detailed streaks). The level changes in steps and holds a little past each edge, so it does not flicker while you pinch. The marks stay the same size on the screen whatever the zoom, so zooming in gives more of them and not bigger ones, and they stay put when you slide the map (the detailed streaks also move along the wind). The Wind detail button says which step you are at (see Wind detail). A longer mark means a stronger wind, up to a limit, and the colour carries the speed: the colours of the Wind streaks near the ground, pale for light wind through blue to violet for a strong one, with the speeds in km/h on the legend card. A spot with almost no wind (under about 0.3 m/s) gets a small dot. Once a model cell covers more than about 60 px, the curves are a smooth fit through the model, not new detail, and the caption says so. It needs the 3-D view and the air picture, which the simulation makes once it has started. Nothing is drawn at eye level, and if the picture already uses all the phone can draw, nothing is drawn and the line under the chips says why. It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Wind height',
    short: 'Which wind the arrows and flow lines draw',
    body: 'The seven chips under “Arrows and flow lines”, in Layers and in the Map view of Air slices: What the fire feels, 10 m, 50 m, 100 m, 300 m, 1 km and 2 km. What the fire feels is the first, and the one the app starts with (see Wind the fire feels). From 50 m up, the number is metres above the ground. 10 m is the model’s own wind about 10 m above open ground, the same wind as the Wind speed map, as the model fits it to the terrain. It is not the wind the fire feels: on a calm night the fire can feel much less wind than this in places, and much more in others, and the caption says to choose What the fire feels to see it. There is no chip for a height between 10 m and 50 m, because the model’s lowest level is about 15 m above the ground and a lower height would only show that level. The caption under the chips says which wind is drawn, how fine the model grid is and when the air is from, for example “Wind at 100 m above the ground · model grid 133 m · air from 14:05.” For What the fire feels it says the size of its cells instead, “Wind the fire feels · 60 m cells · air from 14:05.” When the air is more than 90 seconds older than the picture it says how much older, as the Side view footer does (see Air from), and on the fast model it adds that this is the diagnosed wind (see Diagnosed wind). Your choice is remembered for the next run.',
  },
  {
    term: 'Wind detail',
    short: 'How detailed the wind on the map is',
    body: 'A small button at the bottom left of the map, above the legend, shown while the Wind streaks or the Arrows and flow lines are on: the words “Wind detail” and four dots, one filled for each step reached. Tap it to open a short sheet that says which step you are at, from level 0 to level 4, what the picture is (straight arrows, curved flow lines, detailed streaks, or the Wind streaks moving over the whole area), which wind it draws, and what holds it back: you can zoom in for more, the air model works on cells about 100 to 270 m wide so between its points the wind is a smooth fit (What the fire feels has finer cells, about 60 m), the view already uses all the phone can draw, the wind of the fast model is estimated from the forecast and not simulated, the phone is set to reduce motion so the streaks stand still (the Wind streaks too, at every zoom), or the view has paused to save battery after a minute without a touch. Level 4 of 4 is the detailed streaks of the closest zoom. The button follows your zoom about four times a second, never opens by itself and says nothing aloud as you zoom. It is not shown at eye level when only the arrows and flow lines are on, for the Wind speed map (a coloured map, not marks), in the 2-D map, or while a panel covers the map. With Colour the map by speed on, the arrows are on too, so the button stays. It only reads what is drawn, so it never changes the fire.',
  },
  {
    term: 'Detailed streaks',
    short: 'What the wind looks like at the closest zoom',
    body: 'From about 90 px a model cell, the last step of Arrows and flow lines, the picture changes from long flow lines to detailed streaks. The Wind streaks set to “Near the ground” and the Arrows and flow lines both draw this one picture, and the older moving Wind streaks step aside while it is drawn. “Through the plume” is not changed. Each streak is a short comet: a bright head that travels along the wind, with a tail that thins and fades, born at a random moment, lasting its own time and then starting again. A longer streak is a stronger wind, up to a limit, and the colour is the speed, as in Arrows and flow lines. The streaks bend a little, with small eddies that show more as you zoom in. Where trees are drawn, the streaks ride on the tree tops, part round each crown that stands in their way and close up behind it, and slide along a slope that rises ahead of them. Behind the tallest trees, in the lee of a ridge and downwind of the fire’s plume they curl into a pair of eddies that turn opposite ways. A streak that comes to a crown bends round it in a curve that starts before it, so a forest still has about as many streaks as open ground. The trees and the plume count only for What the fire feels and the 10 m wind: higher up the streaks fly over the trees. What comes from the model and what is added: the direction and the speed along each streak, and the colour, are the air model’s. The bends round trees and ridges, the eddies, the way a streak lifts over a ridge and sinks in its lee, and the way a streak brightens and dims along its length are added for looks, from the shape of the ground and the trees; the model does not calculate them, and the Wind detail sheet says so. The streaks also move faster than the real wind so that you can see them. The higher the Wind height, the less the ground matters, so the eddies fade (to under half at 300 m). They show through the tree tops. If the phone is set to reduce motion the picture stands still. After a minute without a touch the picture holds still too, with the rest of the view, to save battery, and the Wind detail sheet says so; touch the screen and it moves again. A running simulation never lets it hold still. On a classroom screen nobody touches, the view will look stuck after a minute until someone does. It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Paused to save battery',
    short: 'The view holds still after a minute without a touch',
    body: 'After a minute with no touch, no camera move and no change of time, layers or screen size, the whole view holds still and stops drawing, to save battery. The detailed streaks, the Wind streaks, the swaying trees, the flames’ flicker, the pulse of markers and the slow drift of smoke all stop on the picture as it was. Any touch, a camera move, a new time or picture, a layer, the size of the screen or the app coming back to the front wakes it, and it goes on from where it stopped, with no jump. A running simulation never lets the view hold still, because the picture changes with the time. Only a touch wakes it, so a screen that a class only watches will look stuck after a minute until someone touches it. Nothing appears on the map when it pauses: the Wind detail sheet and the line under the Wind height chips say “paused to save battery”, and the debug statistics say “paused”. It changes only whether frames are drawn, never the fire.',
  },
  {
    term: 'Reduced motion',
    short: 'What stands still when the phone is set to reduce motion',
    body: 'When Android is set to reduce motion, the detailed streaks and the older moving Wind streaks stand still, drawn from the wind as it is, and the trees stop swaying but keep their lean, so the direction of the wind still shows. In the side view of Air slices still arrows replace the moving streaks. The fire itself keeps moving: flames, embers and smoke show where the fire is and how hot it is, so they are not stilled. The Wind detail sheet says when reduced motion is what holds the streaks still. It is the phone’s own setting; the app has none of its own.',
  },
  {
    term: 'Map view',
    short: 'The second tab of Air slices',
    body: 'The Air slices tool has two tabs in its header, Side view and Map view. Map view holds the wind arrows and flow lines: the switch (called “Wind arrows and flow lines” there), the Wind height chips, the “Colour the map by speed” chip and the caption are the same ones as in Layers, and they are one setting, so a change made in either is there in the other. While the switch is off it says “Draws the wind on the map: arrows from far away, flow lines when you zoom in.” Map view also has “Turn off the slice” (see Turn off the slice). Pressing a tab drops a line you are placing, so no cross is left on the map, and the tab you chose is kept when you close and reopen the tool. The tool needs the 3-D view: on the 2-D map it says so and has no tabs.',
  },
  {
    term: 'Turn off the slice',
    short: 'Clear the Air slice in one press',
    body: 'The last button of the Air slices tool, on both tabs. One press switches the slice off and clears what goes with it: the line (A and B, or the preset), the curtain in the 3-D view, the picture in the Side view, the probe and its pin on the map, and the recording. It keeps the colour chip you chose and the Layers compass setting. The tool stays open with nothing placed, ready for a new line, and the screen reader hears “Slice turned off.” or, when there was a recording, “Slice turned off. The recording was cleared.” The button is there only while there is a slice to turn off, or a line that Layers switched off, and not while you are placing a line or when only one end is set. When a recording would go, a line under the button says “This also clears the recording.” There is no confirmation and no undo. It is not the same as switching the slice off in Layers, which keeps the line so that opening the tool brings it back, or as closing the tool, which leaves the slice as it is. It only reads the air, so it never changes the fire.',
  },
  {
    term: 'Canopy height',
    short: 'How tall the trees are',
    body: 'Estimated from satellite pictures (Meta and the World Resources Institute), so the trees in the 3-D view stand at about their real height. Tall trees with loose bark can throw embers a long way.',
  },
  {
    term: 'Understorey',
    short: 'The shrubs under the trees',
    body: 'The shrub layer is the ladder that lets flames climb from the ground into the tree crowns. More and taller shrubs mean a higher fire hazard.',
  },
  {
    term: 'Bark hazard',
    body: 'How much loose, stringy bark the trees carry. Smooth gums have little; stringybark has the most and is the worst source of embers.',
  },
  {
    term: 'Grass curing',
    body: 'How dry and golden the grass is, from fresh and green to fully dry. Dry grass burns fast and fierce; green grass hardly burns.',
  },
  {
    term: 'Fire trail',
    body: 'A vehicle track that the NSW Rural Fire Service has classified for firefighting access. Shown separately from ordinary roads.',
  },
];

/**
 * One credit line of Settings → Data and licences. The list names exactly the data the app uses (checked against the
 * data-set records, src/scenario/datasetAttribution.test.ts), and the feeds it can read but does not use yet are marked
 * so nothing is over-claimed.
 */
export interface Attribution {
  name: string;
  use: string;
  licence: string;
  /** Who publishes it. */
  provider?: string;
  /** The credit line the data carry (the same text as the data-set records' `attribution`). */
  attribution?: string;
  /** 'used' (every scenario that needs it), 'fallback' (only when the first choice is missing), 'not-used' (the app can read it but does not use it yet). */
  status?: 'used' | 'fallback' | 'not-used';
}

export const ATTRIBUTIONS: Attribution[] = [
  {
    name: 'NSW Spatial Services (elevation)',
    provider: 'NSW Spatial Services, Department of Customer Service',
    use: 'Ground height for the demo sites: the NSW 5 m elevation model (NSW_5M_Elevation, which the service says is derived from stereo imagery), bundled at 10 m',
    licence: '© Spatial Services NSW, CC BY 4.0',
    attribution: RECORD_ATTRIBUTION.spatial,
    status: 'used',
  },
  {
    name: 'NSW Spatial Services (aerial imagery)',
    provider: 'NSW Spatial Services, Department of Customer Service',
    use: 'Aerial photos of the demo sites (NSW_Imagery, a mosaic of flights from several years), display only',
    licence: 'CC BY 4.0',
    attribution: RECORD_ATTRIBUTION.imagery,
    status: 'used',
  },
  {
    name: 'SRTM / AWS Terrain Tiles (Mapzen Terrarium)',
    provider: 'NASA / U.S. Geological Survey SRTM, tiles by Mapzen on AWS Open Data',
    use: 'Ground height (about 30 m) outside the demo sites',
    licence: 'Public domain (NASA/USGS SRTM); tiles via AWS Open Data',
    attribution: RECORD_ATTRIBUTION.terrarium,
    status: 'fallback',
  },
  {
    name: 'Meta & World Resources Institute',
    provider: 'Meta and World Resources Institute (WRI)',
    use: 'Tree canopy height and cover (High Resolution Canopy Height Maps v1, Tolan et al. 2024)',
    licence: 'CC BY 4.0',
    attribution: RECORD_ATTRIBUTION.meta,
    status: 'used',
  },
  {
    name: 'NSW State Vegetation Type Map (SVTM)',
    provider: 'NSW Department of Climate Change, Energy, the Environment and Water (DCCEEW)',
    use: 'Vegetation formations and classes → fuel types',
    licence: '© State of NSW and DCCEEW, CC BY 4.0',
    attribution: RECORD_ATTRIBUTION.svtm,
    status: 'used',
  },
  {
    name: 'NSW National Parks and Wildlife Service',
    provider: 'NSW National Parks and Wildlife Service (DCCEEW)',
    use: 'Fire history (wildfires and prescribed burns)',
    licence: '© State of NSW and DCCEEW, CC BY 4.0',
    attribution: RECORD_ATTRIBUTION.npws,
    status: 'used',
  },
  { name: 'NSW Spatial Services (roads and fire trails)', provider: 'NSW Spatial Services', use: 'Roads and tracks (Transport Theme) and RFS-classified fire trails for the Roads layer', licence: '© Spatial Services NSW, CC BY 4.0', attribution: '© Spatial Services NSW', status: 'used' },
  { name: 'NSW Spatial Services (addresses)', provider: 'NSW Spatial Services', use: 'Home address points (Geocoded Addressing Theme) for the Homes layer', licence: '© Spatial Services NSW, CC BY 4.0', attribution: '© Spatial Services NSW', status: 'used' },
  { name: 'NSW Spatial Services (place names)', provider: 'NSW Spatial Services', use: 'Place and suburb names (Features of Interest, Administrative Boundaries) to help you find your way', licence: '© Spatial Services NSW, CC BY 4.0', attribution: '© Spatial Services NSW', status: 'used' },
  {
    name: 'NSW Planning (land zoning)',
    provider: 'NSW Department of Planning, Housing and Infrastructure',
    use: 'Residential, village and other built-up land-use zones (ePlanning Land Zoning Map)',
    licence: '© State of NSW and Department of Planning, Housing and Infrastructure, CC BY 4.0',
    attribution: '© State of NSW and Department of Planning, Housing and Infrastructure',
    status: 'used',
  },
  {
    name: 'Open-Meteo',
    provider: 'Open-Meteo.com',
    // Open-Meteo's documentation (read 2026-09-30) says only that 'best match' gives "the best forecast for any given
    // location"; it does not say which models that combines for Australia, and it reports the Bureau of Meteorology's
    // ACCESS-G open data as temporarily suspended. So no model is named that the app cannot verify.
    use: "Weather: forecasts from Open-Meteo's automatic 'best match' (the model it judges best for the location; the answer does not say which), past weather, the year of daily rain behind the drought index, and the historic fire days",
    licence: 'CC BY 4.0 (free for non-commercial use, which includes education)',
    attribution: RECORD_ATTRIBUTION.openMeteo,
    status: 'used',
  },
  {
    name: 'ECMWF IFS (through Open-Meteo)',
    provider: 'European Centre for Medium-Range Weather Forecasts',
    use: "Forecast when 'best match' fails, upper-air levels (IFS 0.25°), the 2019/20 historic fire days (historical forecasts), and, from 2017, part of the archive's default 'best match' behind the year of daily rain (IFS HRES analysis, 9 km)",
    licence: 'CC BY 4.0 (ECMWF open data)',
    status: 'used',
  },
  {
    name: 'NOAA GFS (through Open-Meteo)',
    provider: 'U.S. National Oceanic and Atmospheric Administration',
    use: 'Upper-air levels only when the ECMWF levels are missing',
    licence: 'Public domain (U.S. Government work)',
    status: 'fallback',
  },
  {
    name: 'Copernicus ERA5 (through Open-Meteo)',
    provider: 'Copernicus Climate Change Service / ECMWF',
    use: "Past weather before 2016 (and later dates when the historical forecast is missing) and the 2013 historic fire days; with ERA5-Land and the ECMWF IFS analysis, part of the archive's default 'best match' behind the year of daily rain and temperature for the drought index and the usual yearly rainfall",
    licence: 'CC BY 4.0 through Open-Meteo; contains modified Copernicus Climate Change Service information',
    status: 'used',
  },
  {
    name: 'NSW Rural Fire Service (incidents feed)',
    provider: 'NSW Rural Fire Service',
    use: 'Not used yet: the app can read the current-incidents and fire-danger feeds but does not show them',
    licence: '© NSW RFS, information only',
    status: 'not-used',
  },
  {
    name: 'Geoscience Australia DEA Hotspots',
    provider: 'Geoscience Australia (Digital Earth Australia)',
    use: 'Not used yet: the app can read satellite fire hotspots but does not show them',
    licence: 'CC BY 4.0',
    status: 'not-used',
  },
];

export const REFERENCES: { file: string; title: string }[] = [
  { file: '01-terrain-fire-behaviour.md', title: 'Terrain and fire behaviour' },
  { file: '02-mountain-meteorology.md', title: 'Mountain meteorology' },
  { file: '03-australian-fire-models.md', title: 'Australian fire behaviour models' },
  { file: '04-fuel-moisture.md', title: 'Fuel moisture' },
  { file: '05-fuel-accumulation-history.md', title: 'Fuel accumulation and fire history' },
  { file: '06-embers-spotting.md', title: 'Embers and spotting' },
  { file: '07-fire-atmosphere-coupling.md', title: 'Fire–atmosphere coupling' },
  { file: '08-data-sources-apis.md', title: 'Data sources and APIs' },
  { file: '09-mobile-tech-stack.md', title: 'Mobile technology and field UX' },
  { file: '10-firefighter-education.md', title: 'Firefighter education and safety content' },
];
