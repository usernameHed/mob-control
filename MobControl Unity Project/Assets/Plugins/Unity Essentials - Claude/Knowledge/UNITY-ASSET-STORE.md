# Publishing on the Unity Asset Store: lessons learnt by trial and error

Read before building, uploading or updating an Asset Store package, or writing its store page. Add a line when you learn
something new (see README.md). Submitting, publishing, deprecating and prices are always the owner's own clicks.

## Uploading
- The publisher portal accepts uploads only from Unity 2022.3 or newer. The old Asset Store Tools (2021.3, v5) are too old.
- The portal states the Unity version used for the upload as the package's lowest version. Export and upload from the oldest version you support.
- The lowest supported version you upload from is what the store shows: check on the oldest and the newest version you support, and skip the ones in between (installing extra editors costs hours and can fail).
- "Asset Store Publishing Tools" come only through Package Manager > My Assets with the publisher's Unity ID ("Add to My Assets" first). There is no public download.
- A new throwaway upload project needs `Assets/` and `ProjectSettings/` folders before Unity 6.6 opens it with -executeMethod (else it quits at once on an empty project path assertion).
- Keep an empty Unity project used only for uploading, so the tools never touch the real project. Build the .unitypackage elsewhere and upload it as "pre-exported".
- A scripted upload works: `AssetStoreApi` + `CloudTokenAuthentication(CloudProjectSettings.accessToken)` + `UnityPackageUploader`, from a temporary script added to the tools' assembly with an `.asmref`.
- Newer tools install as an embedded package (`Packages/com.unity.asset-store-tools`): an `.asmref` in Assets then finds no target. Put the temporary script inside that package's Editor folder instead. The tools' .unitypackage stays cached in the user's Unity "Asset Store-5.x" folder after the first download.
- That scripted upload needs a signed-in editor with a window, run with `-executeMethod`, not batch mode. Wait for the editor's sign-in: it was still anonymous after 5 s.
- The API's package id is the store id, not the number in the portal URL. Find the draft by name and status "draft".
- Opening an older upload project in a newer editor can break on its old default packages (an obsolete XR helper package failed to compile, the editor went to Safe Mode and the upload script was never found). Keep the upload project's manifest to the tools and a few built-in modules.
- A Unity ID can be blocked for a publisher: another account added as a user of the publisher can upload.
- After an upload, open the draft's package section ("Refresh Package" if empty). It once showed "0 files" with the right size: check the size and date.
- The same file uploaded from two Unity versions can show a different file count per version: trust the size and date.
- Several sessions may build at once: give every build, compile and upload its own /tmp folder names (shared defaults get wiped).

## Drafts and review
- One draft per update ("Create new draft to edit"). A package already in review keeps its queue place when a new draft is made for it.
- Each published version has its own portal URL: once an update is published, the old link opens an "Obsolete" page. Open the package from All packages to reach the live version (and its "Create new draft to edit").
- Uploading into a key-image slot replaces the old image, and the page saves itself. Check that all 6 tabs are green before saying it is ready.
- Right after a page load the Details tab can show a yellow mark (and Submit greyed) for a few seconds: wait ~5 s before reading the tab marks.
- Submit opens a dialog with a sworn statement ("under penalty of perjury", own or authorized to sell): only the owner ticks it, never a script or an assistant.
- A package already submitted (Pending) shows "Create new draft to edit": the new draft copies its text and media; upload again from each Unity version listed, or the old upload stays for that version.
- Review takes about 10 business days in the queue, then 1-3 days to assign; changes may be asked for.

## What review wants in the package
- A README / documentation inside, a demo that opens without errors, no unrelated assets, and only the render pipelines that really work ticked.
- No other publisher's store asset inside: the EULA forbids reselling it and review rejects it. Replace it (clean-room, from a written spec) or require it as a dependency.
- Code under MIT (or similar) needs a `Third-Party Notices.txt` in the package and a credit in the README. Check each third-party folder's licence file: it may belong to another library.
- Declare package dependencies on upload (the job compiler, Collections, Mathematics, URP...). Say plainly what a buyer on another pipeline will not get.
- Don't put a third party's trademark (an AI vendor's name or logo, for example) in the product's name or art without their written OK. Use "<Name>, powered by X" and add "Not affiliated with or endorsed by X".

## Building the package
- Stage a copy in /tmp, compile it alone (UNITY-TESTING.md), export with Unity in batch mode from the oldest-version throwaway project, and write a `files.txt` (path + GUID) beside it.
- A stage script should refuse game, personal and other-publisher names, user paths, `.meta` files missing or with no asset, duplicate GUIDs, and asmdef references outside the copy. It can also refuse a harmless word: use plain words.
- Owner-only code is cut with a symbol that is never defined (`#if !<PRODUCT>_STORE`, the `#else` kept for the buyer's side) or with an excluded-files list. The owner's own copy keeps everything.
- Folders ending in `~` have no `.meta` and are never exported. Ship such content as a normal folder, or embed it as C# text.
- New folders and files made only for the package (root folder, README) get fixed GUIDs (the md5 of their name, for example), so every rebuild keeps them.
- One shared sub-plugin shipped in two packages with the same GUIDs at different paths makes GUID clashes for buyers who own both: ship it at one shared path.
- Patch only the files that need it: script rewrites change line endings and drop the BOM, and untouched files should stay byte-identical.
- When unpacking a .unitypackage with a script, skip entries with an empty pathname (one Unity package has one).
- Never ship large generated data the buyer can make in one click. Demo data in StreamingAssets goes into every build of the buyer: say in the README to delete it with the demo.

## Updating an existing package
- Every file keeps its shipped path and GUID. A renamed asmdef keeps its shipped file name: import does not rename a file with the same GUID, so the old one stays beside the new (two asmdefs in one folder).
- Never ship the user's save data (a settings or bookmarks asset): an update overwrote buyers' data. Create it on first use instead.
- Find the plugin's folder from its asmdef or a GUID, never a fixed path: the store layout differs from the repository's.
- A namespace change breaks buyers' scripts: say so in the release note.
- Old demos made for the built-in pipeline show pink in URP/HDRP: point buyers to the Render Pipeline Converter in the README.

## Store page and media
- Images: cover 1950x1300, card 420x280, icon 160x160, social 1200x630; screenshots at 1950x1300 or about 1920x1080.
- The description editor takes no pictures. The gallery takes png, jpg, webp, svg and mp4 files and YouTube or Vimeo links (video first); it refuses GIFs.
- Keywords: up to 15, and the field refuses some words.
- There is no separate documentation field: put the docs link in the description and in the technical details.
- The long render-pipeline paragraph is Unity's own fixed text; only the 4 pipeline boxes are yours.
- The AI-use box is the owner's call: tick it with a short factual note, or leave it off. Ask.
- Portal forms driven from a browser script: the keyword field takes a word only with ~2 s between Enter and the next click;
  a key-image or gallery input given several files at once keeps only the first, and gallery uploads sent faster than ~10 s
  apart can drop one: upload one file at a time and count the thumbnails.
- A browser-driven YouTube upload takes about 10 MB at most: upload a re-encoded copy (720p, two-pass, for ~2 minutes).
  Fetching the full file from a local web server inside the page makes the browser ask for local network access (a prompt
  on the user's screen): don't.
- Build the package from the committed files (git archive), not the working tree: the owner's uncommitted scene edits
  otherwise ship.
- Short texts sell better: the problem, the solution, 3 bullets. Keep the long version for the README or a website.
- Store pictures show the buyer's view only: no owner-only panels, emails, account initials or personal files.
