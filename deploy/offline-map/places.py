"""Cuts places (GeoJSON, one per line) into half-degree squares: OUT/<row>_<column>_<a|b>.json, gzipped.

a: what a rider can't do without (F fuel, M medical, R repair); b: what is nice to have (E food, S stay).
Each file is a list of [kind, latitude, longitude, name, detail, phone]. index.json lists the squares there are.
"""
import collections, gzip, json, math, os, sys

FOOD = {"restaurant", "cafe", "fast_food", "food_court"}
MEDICAL = {"hospital": "Hospital", "clinic": "Clinic", "doctors": "Doctor", "pharmacy": "Pharmacy"}
REPAIR = {"motorcycle": "Motorcycle shop", "motorcycle_repair": "Motorcycle repair", "car_repair": "Car repair", "tyres": "Tyres"}
STAY = {"hotel": "Hotel", "guest_house": "Guest house", "hostel": "Hostel", "motel": "Motel", "camp_site": "Camp site",
        "alpine_hut": "Hut", "wilderness_hut": "Hut", "chalet": "Chalet"}


def corners(geometry):
    if geometry["type"] == "Point":
        yield geometry["coordinates"]
        return
    stack = [geometry["coordinates"]]
    while stack:
        item = stack.pop()
        if isinstance(item[0], (int, float)):
            yield item
        else:
            stack.extend(item)


def describe(tags):
    amenity, shop, tourism = tags.get("amenity"), tags.get("shop"), tags.get("tourism")
    if amenity == "fuel":
        return "F", tags.get("brand") or tags.get("operator") or ""
    if amenity in MEDICAL:
        return "M", MEDICAL[amenity]
    if shop in REPAIR:
        return "R", REPAIR[shop]
    if amenity in FOOD:
        return "E", (tags.get("cuisine") or "").split(";")[0].replace("_", " ").capitalize()
    if tourism in STAY:
        return "S", STAY[tourism]
    return None


def main(out, files):
    squares, seen, count = collections.defaultdict(list), set(), collections.Counter()
    for path in files:
        with open(path, encoding="utf-8") as lines:
            for line in lines:
                line = line.strip("\x1e\n ")
                if not line:
                    continue
                feature = json.loads(line)
                tags = feature["properties"]
                found = describe(tags)
                if not found or tags.get("disused") == "yes" or tags.get("abandoned") == "yes":
                    continue
                kind, detail = found
                points = list(corners(feature["geometry"]))
                lon = round((min(p[0] for p in points) + max(p[0] for p in points)) / 2, 5)
                lat = round((min(p[1] for p in points) + max(p[1] for p in points)) / 2, 5)
                name = (tags.get("name:en") or tags.get("name") or "").strip()[:80]
                if not name and kind in "ES":
                    continue  # an unnamed restaurant helps nobody; unnamed fuel does
                key = (kind, round(lat, 3), round(lon, 3), name)
                if key in seen:  # border areas are in two countries' files; stations are drawn as point and as area
                    continue
                seen.add(key)
                count[kind] += 1
                phone = (tags.get("contact:phone") or tags.get("phone") or tags.get("contact:mobile") or "").split(";")[0].strip()[:20]
                squares[f"{math.floor(lat * 2)}_{math.floor(lon * 2)}_{'b' if kind in 'ES' else 'a'}"].append(
                    [kind, lat, lon, name, detail[:40], phone])

    os.makedirs(out, exist_ok=True)
    largest = total = 0
    for square, places in squares.items():
        data = gzip.compress(json.dumps(places, ensure_ascii=False, separators=(",", ":")).encode(), mtime=0)
        largest, total = max(largest, len(data)), total + len(data)
        with open(f"{out}/{square}.json", "wb") as f:
            f.write(data)
    with open(f"{out}/index.json", "wb") as f:
        f.write(gzip.compress(json.dumps(sorted(squares)).encode(), mtime=0))
    print(f"{sum(count.values())} places {dict(count)} in {len(squares)} squares, {total / 1e6:.1f} MB, largest {largest / 1e3:.0f} KB")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2:])
