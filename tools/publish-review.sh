#!/bin/bash
# Puts the review page online at https://dashboard.belfiore.me/mobcontrol/ (the dashboard's private "mobcontrol" area):
# this page (tools/review), the element gallery (_Claude/brief/reference/gallery: one pair per element of the game,
# the original on the left and ours on the right, made from Voodoo's footage, never in git) and the last Luna Build
# Develop (LunaTemp/stage4/develop: the game page iframe.html and its engine and assets, not the Playground shell
# around it). Run it again after a Build Develop or a new gallery to update the page.
#   tools/publish-review.sh            (add --local to try it in the dashboard's `npm run preview`)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BUILD="$ROOT/MobControl Unity Project/LunaTemp/stage4/develop"
GALLERY="$ROOT/_Claude/brief/reference/gallery"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
mkdir -p "$STAGE/ref/gallery" "$STAGE/play"
# the page carries a copy of gallery.json between its <script id="gallery"> tags: refresh it from the gallery folder
python3 - "$ROOT/tools/review/index.html" "$GALLERY/gallery.json" "$STAGE/index.html" <<'EOF'
import re, sys
page, data, out = sys.argv[1:4]
html = open(page).read()
json = open(data).read().strip()
html = re.sub(r'(<script id="gallery" type="application/json">\n).*?(\n</script>)', lambda m: m.group(1) + json + m.group(2), html, count=1, flags=re.S)
open(out, 'w').write(html)
open(page, 'w').write(html)
EOF
cp "$GALLERY"/*.jpg "$GALLERY"/*.gif "$STAGE/ref/gallery/"
cp "$BUILD/iframe.html" "$BUILD/luna.json" "$STAGE/play/"
# iOS shows its text-selection loupe on a long press unless the page refuses selection and callouts (Luna's page does not)
sed -i '' 's|</head>|<style>html,body,canvas{-webkit-user-select:none;user-select:none;-webkit-touch-callout:none;touch-action:none;-webkit-tap-highlight-color:transparent}</style></head>|' "$STAGE/play/iframe.html"
# opened on its own, the end tap goes to the store (Luna's develop build only tells its Playground editor)
python3 -c "import sys; p=sys.argv[1]; s=open(p).read(); open(p,'w').write(s.replace('</body>', '<script>' + open(sys.argv[2]).read() + '</script></body>', 1))" "$STAGE/play/iframe.html" "$ROOT/tools/review/store-cta.js"
cp -R "$BUILD/engine" "$BUILD/js" "$BUILD/assets" "$STAGE/play/"
du -sh "$STAGE"
node /Users/hed/GIT/Unity/dashboard/tools/areas/upload.mjs mobcontrol "$STAGE" "$@"
