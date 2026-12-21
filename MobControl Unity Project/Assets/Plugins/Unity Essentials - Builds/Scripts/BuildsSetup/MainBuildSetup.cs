using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;
using UnityEssentials.SceneWorkflow.PropertyAttribute.SceneReference;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// The build setups of the project (one per kind of build: the game, its dev version, a server, a tool...) and the
    /// one in use, applied to the Player Settings and the Build Profiles by the tool (MainBuildSetupEditor). One asset
    /// per project. The game can ask which build it is: MainBuildSetup.Instance.IsCurrent("GAME", "GAME_DEV").
    /// </summary>
    [CreateAssetMenu(fileName = "MainBuildSetup", menuName = "UnityEssentials/Build Setup/MainBuildSetup")]
    public class MainBuildSetup : SingletonScriptableObject<MainBuildSetup>
    {
        public int CurrentIndex = 0;
        public List<BuildSetupItem> BuildsSetups = new List<BuildSetupItem>();

#if UNITY_EDITOR
        /// <summary>
        /// A setting of the project that matters when building (which store the build is for, for example):
        /// one field of any asset, shown and editable at the top of the inspector of the MainBuildSetup.
        /// </summary>
        [Serializable]
        public class ImportantSetting
        {
            //the asset that holds the setting
            public UnityEngine.Object Target;
            //the name of its field (the path of the serialized property)
            public string Property;
            //the name shown in the inspector (empty: the name of the field)
            public string Label;
        }

        //editor only: not in the builds, and the assets it points to are not pulled into them
        public List<ImportantSetting> ImportantSettings = new List<ImportantSetting>();

        /// <summary>
        /// The ids of the project in each store, used by the box "Launch in Prod" of the tool (LaunchInProd), which
        /// makes the links of the stores from them (the links themselves are the same for every project: in the code).
        /// Set once per project, in the box > Settings. No secret here: the secrets are read from the .env of the project.
        /// </summary>
        [Serializable]
        public class StoresSettings
        {
            /// the store the Windows / macOS builds are sent to by Launch in Prod
            public enum DesktopStoreKind
            {
                Epic,
                Steam,
                None,
            }

            [Header("Windows / macOS store")]
            [Tooltip("Where Launch in Prod sends the Windows / macOS builds: Epic Games Store (BuildPatchTool), Steam (SteamCMD), or None (build only). A project can also choose it from its own code (LaunchInProd.GetIsSteam): then that wins")]
            public DesktopStoreKind DesktopStore = DesktopStoreKind.Epic;

            [Header("To fill: iOS (App Store Connect)")]
            [Tooltip("Apple ID of the app: App Store Connect > the app > App Information > Apple ID (the number after /apps/ in its links)")]
            public string AppStoreAppId = "";
            [Tooltip("Team id of the Apple Distribution certificate: developer.apple.com > Membership (or Xcode > Settings > Apple Accounts)")]
            public string AppleTeamId = "";

            [Header("To fill: Android (Google Play Console)")]
            [Tooltip("Id of the developer account: the number after /developers/ in the links of the Play Console")]
            public string PlayDeveloperId = "";
            [Tooltip("Id of the app in the Play Console: the number after /app/ in its links (not the package name)")]
            public string PlayAppId = "";
            [Tooltip("Id of the Production track: Test and release > Production, the number after /tracks/ in the link")]
            public string PlayProductionTrackId = "";

            [Header("To fill: Epic Games Store")]
            [Tooltip("Epic Dev Portal > Organization > Organization settings (o-…)")]
            public string EpicOrganizationId = "";
            [Tooltip("Epic Dev Portal > the product > Product settings > General > Product ID")]
            public string EpicProductId = "";
            [Tooltip("Epic Dev Portal > the product > Epic Games Store > Artifacts and binaries: id of the artifact")]
            public string EpicArtifactId = "";
            [Tooltip("Name of the organization in the links of the Epic Dev Portal: /portal/en-US/<this>/products/…")]
            public string EpicPortalOrganizationSlug = "";
            [Tooltip("Name of the product in the links of the Epic Dev Portal: …/products/<this>/epic-games-store/…")]
            public string EpicPortalProductSlug = "";
            [Tooltip("Id of the store page of the product in the links of the Epic Dev Portal: …/artifacts-and-binaries/<this (p-…)>/…")]
            public string EpicPortalStoreId = "";

            [Header("To fill: Steam (Steamworks)")]
            [Tooltip("Steamworks > the app: its App ID (the number in the links of partner.steamgames.com/apps/…)")]
            public string SteamAppId = "";
            [Tooltip("Steamworks > the app > SteamPipe > Depots: id of the Windows depot")]
            public string SteamWindowsDepotId = "";
            [Tooltip("Steamworks > the app > SteamPipe > Depots: id of the macOS depot (it must be in the packages of the app, else the players do not get it)")]
            public string SteamMacOSDepotId = "";
            [Tooltip("Login name of the Steam account that uploads the builds (not its email, not its profile name), with the rights to edit the app and publish in Steamworks. Its password can be kept in the .env of the project (Steam Password Env Key), else SteamCMD asks it in the terminal; the Steam Guard code is always typed there")]
            public string SteamAccount = "";

            [Header("Defaults (change only if needed)")]
            [Tooltip("Folder of the builds, relative to the project")]
            public string BuildFolder = "Build";
            [Tooltip("Folder of the Xcode project made by the iOS build of prod, relative to the project")]
            public string XcodeProdFolder = "Build/IOS";
            [Tooltip("Folder of the Xcode project made by the iOS build of dev, relative to the project")]
            public string XcodeDevFolder = "Build/IOS_DEV";
            public string XcodeScheme = "Unity-iPhone";
            [Tooltip("Folder of the .xcarchive made by Archive, relative to the project")]
            public string XcodeArchivesFolder = "Build/IOS_Archives";
            [Tooltip("Key of the client id of the BuildPatchTool client in the .env of the project")]
            public string EpicClientIdEnvKey = "epicBuildPatchToolClientId";
            [Tooltip("Key of the client secret of the BuildPatchTool client in the .env of the project")]
            public string EpicClientSecretEnvKey = "epicBuildPatchToolClientSecret";
            [Tooltip("Folder of the Android builds, relative to the project: <product>.aab (prod, for Google Play) and <product>.apk (dev, to install by hand)")]
            public string AndroidFolder = "Build/Android";
            [Tooltip("Folder of the Windows builds, relative to the project: <product> [dev ]<version>/<product>.exe")]
            public string WindowsFolder = "Build/Windows";
            [Tooltip("Folder of the macOS builds, relative to the project: <product> [dev ]<version>.app")]
            public string MacOSFolder = "Build/MacOS";
            [Tooltip("Script that sends a .aab to Google Play (as a draft release), relative to the project, run as: python <script> <aab>. Next to it: venv/ (optional). Empty: Publish opens the release page and shows the .aab to drag & drop")]
            public string AndroidPublishScript = "";
            [Tooltip("Key of the password of the Android keystore in the .env of the project (filled in Publishing Settings when empty)")]
            public string AndroidKeystorePassEnvKey = "androidKeystorePassword";
            [Tooltip("Key of the password of the key alias of the Android keystore in the .env of the project")]
            public string AndroidKeyAliasPassEnvKey = "androidKeyAliasPassword";
            [Tooltip("Where BuildPatchTool is downloaded, relative to the project (out of Assets, out of git)")]
            public string EpicBuildPatchToolFolder = "../BuildTools/BuildPatchTool";

            //where Publish (Windows / macOS) of Epic looks for the build to send (the folder of the build, or a folder
            //holding it: ex a build received from a teammate, unzipped anywhere). Edited in the Epic rows of the box, not in Settings
            public ExternalFolderReference EpicWindowsBuildFolder = new ExternalFolderReference("Build/Windows");
            public ExternalFolderReference EpicMacOSBuildFolder = new ExternalFolderReference("Build/MacOS");

            [Tooltip("Where SteamCMD (the tool of Valve to upload a build) is downloaded, relative to the project (out of Assets, out of git)")]
            public string SteamCmdFolder = "../BuildTools/SteamCMD";
            [Tooltip("Key of the password of the Steam account in the .env of the project: the upload script reads it from the .env and gives it to SteamCMD (never copied, never written in a script)")]
            public string SteamPasswordEnvKey = "steamBuildPassword";
            [Tooltip("Name of the .app in the macOS depot: the macOS launch option of Steamworks points to it, the same for every version. Empty: <product>.app")]
            public string SteamMacAppName = "";
            [Tooltip("Branch set live after an upload (ex: beta). Empty: nothing set live (set the build live by hand in Steamworks). Steam never lets a tool set the default branch live")]
            public string SteamSetLiveBranch = "";
            //where Upload of Steam looks for the build of each platform, as the Epic ones
            public ExternalFolderReference SteamWindowsBuildFolder = new ExternalFolderReference("Build/Windows");
            public ExternalFolderReference SteamMacOSBuildFolder = new ExternalFolderReference("Build/MacOS");

            //the links of the stores, the same for every project: {Name} is replaced by the field Name above.
            //Shown greyed in the tool (click one to edit it, if a store changes its links)
            [Header("Links (common to every project: click one to edit it)")]
            public string AppStoreConnectUrl = "https://appstoreconnect.apple.com/apps/{AppStoreAppId}/distribution/ios/version/deliverable";
            public string PlayAppListUrl = "https://play.google.com/console/u/0/developers/{PlayDeveloperId}/app-list";
            public string PlayDashboardUrl = "https://play.google.com/console/u/0/developers/{PlayDeveloperId}/app/{PlayAppId}/app-dashboard";
            public string PlayProductionUrl = "https://play.google.com/console/u/0/developers/{PlayDeveloperId}/app/{PlayAppId}/tracks/{PlayProductionTrackId}";
            public string EpicPortalUrl = "https://dev.epicgames.com/portal/en-US/{EpicPortalOrganizationSlug}/products/{EpicPortalProductSlug}/epic-games-store/artifacts-and-binaries/{EpicPortalStoreId}/edit/{EpicArtifactId}/?order=desc&sortBy=lastArtifactOrBuildUpdatedAt";
            //kept for the assets that have it, but not used: the download links of the store tools are in the code
            //(EpicUpload, SteamUpload), so an edited asset can never make the tool download something else
            [HideInInspector]
            public string EpicBuildPatchToolDownloadUrl = "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/BuildPatchTool.zip";
            //the version code of the last .aab (prod, for Google Play) built: Google Play refuses a code it already has, so
            //the tool asks for a higher one before the next .aab (LaunchInProd.AndroidCodeNeedsIncrease). Set by the tool
            [HideInInspector]
            public int AndroidLastBuiltVersionCode;
            public string SteamBuildsUrl = "https://partner.steamgames.com/apps/builds/{SteamAppId}";
            [HideInInspector]
            public string SteamCmdDownloadMacUrl = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_osx.tar.gz";
            [HideInInspector]
            public string SteamCmdDownloadWindowsUrl = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";

            [Header("To fill: Web (WebGL)")]
            [Tooltip("Name of the game in the url of the web build (lower case letters, digits and '-'): {Prefix} of Web Url is this for prod, this-dev for dev. Given to the deploy script. Empty: no Deploy")]
            public string WebGameName = "";
            [Tooltip("Script that sends a WebGL build to the web host, relative to the project (ex: Tools/deploy.mjs). Run by its extension (.mjs/.js/.cjs: Node, .py: Python 3, .sh: bash, .ps1: PowerShell, .bat/.cmd: cmd, else as a program) as: <script> <Web Game Name> <prod|dev> <build folder>. The keys of the project's .env are given to it as environment variables. One line per file sent, \"  <path> (<size>)\", moves the progress bar; exit code 0 means sent. Empty: no Deploy")]
            public string WebDeployScript = "";
            [Tooltip("Folder of the WebGL build of prod (the one with index.html), relative to the project")]
            public string WebProdFolder = "Build/WebGL";
            [Tooltip("Folder of the WebGL build of dev, relative to the project")]
            public string WebDevFolder = "Build/WebGL_DEV";
            [Tooltip("Port of the local server of Play > Local (http://localhost:<port>/ for prod, <port + 1> for dev)")]
            public int WebLocalPort = 8000;
            [Tooltip("Url of the deployed web build, opened after a deploy: {Prefix} is Web Game Name for prod, Web Game Name-dev for dev (ex: https://example.com/{Prefix}/). Empty: no link")]
            public string WebUrl = "";

            [Header("To fill: Playable (Unity Playworks / Luna)")]
            [Tooltip("Port of the Unity Playworks window's Start server (8000 by default). The playable's own server (Play in Chrome, the phone) uses this port + 100")]
            public int PlayableLocalPort = 8000;
        }

        public StoresSettings Stores = new StoresSettings();

        /// <summary>
        /// Files of the project sent to a server by the box "Server files" of the tool (ServerFiles), shown when the
        /// current setup builds a dedicated server: every file of the folder (and its subfolders, without the .meta) is
        /// zipped flat and posted to the URL of prod, or of dev when the name of the setup ends with DEV. Ex: the pictures
        /// the game downloads from the server. No secret here: the password is read from the .env of the project.
        /// </summary>
        [Serializable]
        public class ServerFilesSettings
        {
            [Tooltip("URL the zip is posted to, and Delete sent to, for a prod setup (https: the password is never sent over plain http, except to localhost)")]
            public string ProdUrl = "";
            [Tooltip("URL the zip is posted to, and Delete sent to, for a dev setup (name ending with DEV)")]
            public string DevUrl = "";
            [Tooltip("Folder of the project holding the files to send (subfolders included, the .meta left out)")]
            public FolderReference Folder;
            [Tooltip("Name of the form field of the zip, read by the server")]
            public string ZipField = "files";
            [Tooltip("Login sent in the headers of Send and Delete")]
            public string User = "";
            public string UserHeader = "username";
            public string PasswordHeader = "password";
            [Tooltip("Key of the password in the .env of the project (sent only to https URLs, or to localhost)")]
            public string PasswordEnvKey = "";
            [Tooltip("Key of the password of the dev server in the .env of the project. Empty: same key as prod")]
            public string PasswordEnvKeyDev = "";
            [Tooltip("Folder, in Application.persistentDataPath, where the game keeps the files it downloaded (button Local cache). Empty: no button")]
            public string LocalCacheFolder = "";

            /// <summary>
            /// An asset that updates something on the server by one of its methods (ex: a setup pushed to an API): the
            /// box shows a Push button that calls it, found by its name (the tool does not know the class of the asset).
            /// The method takes no parameter, or a bool first (true: the dev server, false: prod), the others optional.
            /// </summary>
            [Serializable]
            public class AssetPush
            {
                public UnityEngine.Object Target;
                public string Method;
            }

            public List<AssetPush> AssetPushes = new List<AssetPush>();
        }

        public ServerFilesSettings ServerFiles = new ServerFilesSettings();
#endif
        /// the setup in use, or null when there is none (no setup yet, or an index out of the list)
        public BuildSetupItem Current => CurrentIndex >= 0 && CurrentIndex < BuildsSetups.Count ? BuildsSetups[CurrentIndex] : null;

        /// true when the setup in use has one of these names, ex: IsCurrent("CLIENT", "CLIENT_DEV")
        public bool IsCurrent(params string[] current)
        {
            BuildSetupItem setup = Current;
            return setup != null && current.Contains(setup.SetupName);
        }
    }
}
