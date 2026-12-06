#!/usr/bin/env bash
# Turns one original photo into the responsive set the website serves for a photo slot:
#   src/Web/BBG.Web.UI/wwwroot/photos/<name>-{640,1280,1920}.{webp,jpg}
# Resized (never enlarged), compressed for Indian mobile networks, and stripped of metadata, including GPS.
# Needs ImageMagick 7 ("magick") with WebP support.
#   usage: tools/photos/prepare.sh <original.jpg> <name>
set -euo pipefail
src=${1:?original photo}; name=${2:?slot name, e.g. hero}
case "$name" in *[!a-z0-9-]*) echo "name: lowercase letters, digits and hyphens only" >&2; exit 1;; esac
out="$(cd "$(dirname "$0")/../.." && pwd)/src/Web/BBG.Web.UI/wwwroot/photos"
mkdir -p "$out"
for w in 640 1280 1920; do
  magick "$src" -auto-orient -strip -resize "${w}x>" -colorspace sRGB -quality 78 "$out/$name-$w.jpg"
  magick "$src" -auto-orient -strip -resize "${w}x>" -colorspace sRGB -quality 72 -define webp:method=6 "$out/$name-$w.webp"
done
ls -l "$out/$name"-*
echo "Now add \"$name\" to SitePhotos.cs with a description of the photo."
