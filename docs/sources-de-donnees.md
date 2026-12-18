# Sources de données de FireSim

Établi le 18 décembre 2026, d'après les fichiers du dépôt: `public/demo/*/…json`, `public/demo/provenance.json`, les scripts `scripts/fetch-demo-*.mjs`, et le code de `src/data` et `src/scenario`. Les sources ont été choisies lors de sessions précédentes; ce document les relève, il ne les rechoisit pas.

Les sections A et B couvrent l'application. La section C couvre l'étude de la falaise (hors application). La section D liste ce qui a été étudié mais n'est pas branché.

Pour le détail technique (formats, CORS, limites d'usage, vérifications en direct), voir `docs/research/08-data-sources-apis.md`.

## A. Terrain et environnement des sites

Neuf sites de démonstration sont embarqués: Barrington, Budawangs, Gospers, Grose, Kanangra, Katoomba, Thredbo, Tomah et Warrumbungles. Chacun couvre 9 km × 9 km. Les données ont été récupérées le 27 septembre 2026 (Tomah le 7 octobre; les couches de contexte le 29 septembre).

| Source | Ce qu'elle apporte | Licence |
|---|---|---|
| **NSW Spatial Services, modèle d'élévation à 5 m** (`NSW_5M_Elevation`) | Altitude du sol, donc pentes et orientations. C'est le relief principal du modèle de feu, rééchantillonné à 10 m. Le service le décrit comme issu d'images stéréo (Katoomba: de 247 à 1 076 m). | CC BY 4.0 |
| **AWS Terrain Tiles (Terrarium), SRTM 1″** (environ 30 m) | Relief de repli, plus grossier (tuiles de zoom 13). | Domaine public |
| **NSW Spatial Services, imagerie aérienne** (`NSW_Imagery`, zoom 15) | Photo aérienne à 8 m, utilisée pour l'aspect visuel du terrain en 3D. | CC BY 4.0 |
| **Meta et WRI, cartes de hauteur de canopée** (Tolan et al. 2024) | Hauteur de canopée (90e centile et moyenne) et fraction de couverture, qui décrivent la structure de la végétation. Pixels de 1,19 m, ramenés à 20 m. | CC BY 4.0 |
| **NSW, carte des types de végétation** (SVTM, types de communautés végétales) | Type de végétation (classe, formation, nom), qui sert de base au type de combustible. | CC BY 4.0 |
| **NPWS, historique des feux** (`NPWS_Fire_History`) | Feux passés (feux de forêt ou brûlages dirigés), avec nom, année, dates et superficie. Utile pour l'âge du combustible. | CC BY 4.0 |
| **NSW Spatial Services, transport** (`RoadSegment`, `ClassifiedFireTrail`) | Routes et pistes coupe-feu classées. | CC BY 4.0 |
| **NSW Spatial Services, adresses** (`AddressPoint`) | Emplacement des habitations, c'est-à-dire ce qui est exposé. | CC BY 4.0 |
| **NSW Planning, zonage (ePlanning)** | Zones résidentielles et bâties. | CC BY 4.0 |
| **NSW Spatial Services, toponymes** (`PlacePoint` et banlieues) | Noms de lieux et de banlieues, pour s'orienter sur la carte. | CC BY 4.0 |

## B. Météo et alertes

| Source | Ce qu'elle apporte |
|---|---|
| **Open-Meteo, prévisions** (`best_match` et ECMWF IFS) | Environ 42 variables horaires, sans clé d'accès. Température, humidité et point de rosée à 2 m, précipitations, nébulosité, rayonnements (global, direct, diffus), vent à 10, 80, 120 et 180 m avec rafales, hauteur de couche limite, CAPE, déficit de pression de vapeur, humidité du sol et pression. Elle donne aussi des profils par niveaux de pression (925, 850 hPa…) pour initialiser l'atmosphère 3D. |
| **Open-Meteo, prévisions rejouées** (ECMWF IFS, depuis 2016) | Les mêmes variables pour des dates passées. |
| **Open-Meteo, archive ERA5** | Horaire avant 2016. Pluie et températures maximale et minimale quotidiennes, pour l'indice de sécheresse KBDI. |
| **Repli pour les niveaux de pression** (ECMWF IFS 0,25° puis GFS) | Profils verticaux quand le modèle principal n'en fournit pas. |
| **Rejeux historiques embarqués** (`public/replays`) | Séries Open-Meteo figées: Katoomba (octobre 2013), Warrumbungles (janvier 2013), Gospers, Grose, Kanangra et Budawangs (décembre 2019), Thredbo (janvier 2020). Un fichier quotidien sur 365 jours accompagne chaque rejeu. |
| **NSW RFS, `majorIncidents.json`** | Incidents majeurs en cours. |
| **NSW RFS, `fdrToban.xml`** | Niveau de danger officiel et interdiction totale de feu par district, affichés à côté de l'indice calculé par le modèle. |

## C. Étude de la falaise (hors application)

Dossier: `studies/cliff-from-photo/01-single-photo-depth/`.

- **Une seule photo**, fournie par le propriétaire du projet le 12 octobre 2026 (`inputs/photo.jpg`, 1200 × 630 px, sans coordonnées). Sa source et sa licence ne sont pas enregistrées: tant qu'elles ne le sont pas, elle est à traiter comme tous droits réservés (voir `inputs/README.md`).
- **Modèles de profondeur**: Depth Anything 3 (variantes Mono, Metric et Large 1.1) et Depth Anything V2 Large, de 1,3 à 1,6 Go chacun. Ils devinent une carte de profondeur à partir de l'image seule. Le résultat est un relief plausible, pas une géométrie mesurée: l'échelle, la direction de la paroi et la saillie des corniches sont des suppositions (l'étude suppose une paroi à 600 m).

## D. Étudiées mais absentes du code

La note de recherche `docs/research/08-data-sources-apis.md` évalue d'autres sources. Leurs hôtes n'apparaissent pas dans ce que le code appelle:

- **BoM** (observations de stations): pas de CORS, et le site interdit le moissonnage.
- **ESA WorldCover.**
- **DEA** (humidité du combustible vivant par Sentinel-2).
- **Modèle d'élévation de Geoscience Australia.**
