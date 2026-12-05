#!/bin/bash
# luna-decode.sh "<text in Jakefile.js>" [before] [after] [count]: prints Luna's obfuscated Node pipeline around a
# string with its string table decoded (the file hides every name behind _0x2965(index)). Used to find how Build
# Develop works (see _Claude/LUNA.md, "Building without the window").
set -e
LUNA="$(cd "$(dirname "$0")/../.." && pwd)/Luna"
JAKEFILE="$LUNA/pipeline/Jakefile.js"
NODE="$LUNA/tools/node/mac64/bin/node"
python3 - "$JAKEFILE" <<'PY'
import sys
s=open(sys.argv[1],encoding='utf-8',errors='replace').read()
# the string table and its shuffle: everything up to the shuffle call, closed early
k=s.find('(_0xaf86,0x'); st=s.rfind('(function(',0,k); e=s.find(')',k+len('(_0xaf86,0x'))+1
open('/tmp/luna-jake-prefix.js','w').write(s[:st]+s[st:e]+');')
PY
"$NODE" -e '
const fs=require("fs"),vm=require("vm");
const ctx={console,require,process,module:{exports:{}},exports:{}};
vm.runInNewContext(fs.readFileSync("/tmp/luna-jake-prefix.js","utf8")+";globalThis.__f=_0x2965;",ctx,{timeout:60000});
const f=ctx.__f, s=fs.readFileSync(process.argv[1],"utf8");
const key=process.argv[2], before=+(process.argv[3]||200), after=+(process.argv[4]||2000), count=+(process.argv[5]||1);
let i=s.indexOf(key), n=0;
while(i>=0&&n<count){console.log("=== at",i);console.log(s.slice(Math.max(0,i-before),i+after).replace(/_0x[0-9a-f]+\((0x[0-9a-f]+)\)/g,(m,h)=>{try{return JSON.stringify(f(parseInt(h,16)))}catch(e){return m}}).replace(/\\x20/g," "));i=s.indexOf(key,i+1);n++;}
' "$JAKEFILE" "$@"
