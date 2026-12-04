using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    public static class ExtWindowComands
    {
        public static void Execute(string commandeLine)
        {
            Debug.Log("command: " + commandeLine);
            try
            {
#if UNITY_EDITOR_WIN
                Process cmd = Process.Start("CMD.exe", commandeLine);
                cmd.WaitForExit();
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
                Process cmd = Process.Start("ln", "-s " + commandeLine);
                cmd.WaitForExit();
#endif
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Unable to launch app: " + e.Message);
            }
        }

        public static void ExecuteMultiple(params string[] commandeLine)
        {
            try
            {
                StringBuilder comands = new StringBuilder();
                comands.Append("/C ");
                for (int i = 0; i < commandeLine.Length; i++)
                {
                    Debug.Log("command: " + commandeLine[i]);
                    if (i != 0)
                    {
                        comands.Append("&");
                    }
                    comands.Append(commandeLine[i]);
                }

#if UNITY_EDITOR_WIN
                Process cmd = Process.Start("CMD.exe", comands.ToString());
                cmd.WaitForExit();
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
                Debug.LogError("use ExecuteMultipleOnMac()");
                
#endif
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Unable to launch app: " + e.Message);
            }
        }
        public static void ExecuteMultipleOnMac(params string[] commandLine)
        {
            try
            {
                StringBuilder comands = new StringBuilder();
                comands.Append("/C ");
                for (int i = 0; i < commandLine.Length; i++)
                {
                    Debug.Log("command: " + commandLine[i]);
                    if (i != 0)
                    {
                        comands.Append("&");
                    }
                    comands.Append(commandLine[i]);
                }

#if UNITY_EDITOR_WIN
                Debug.LogError("use ExecuteMultiple()");
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
                string combinedCommands = string.Join("; ", commandLine);

// AppleScript commands to always open a new Terminal window
                string[] appleScriptCommands = {
                    "-e 'tell application \"Terminal\"'",
                    $"-e 'do script \"{combinedCommands.Replace("\"", "\\\"")}\"'", // opens new window automatically
                    "-e 'activate'",
                    "-e 'end tell'"
                };
                
                //open existing temrinal if possible
                //string[] appleScriptCommands = {
                //    "-e 'tell application \"Terminal\"'",
                //    "-e 'if not (exists window 1) then'",
                //    "-e 'reopen'",
                //    "-e 'delay 1'",
                //    "-e 'end if'",
                //    "-e 'set theWindow to window 1'",
                //    "-e 'activate theWindow'",
                //    $"-e 'do script \"{combinedCommands.Replace("\"", "\\\"")}\" in theWindow'",
                //    "-e 'activate'",
                //    "-e 'end tell'"
                //};


                string appleScript = string.Join(" ", appleScriptCommands);

                Process.Start(new ProcessStartInfo()
                {
                    FileName = "/usr/bin/osascript",
                    Arguments = appleScript,
                    UseShellExecute = false
                });
#endif
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Unable to launch app: " + e.Message);
            }
        }

        public static void ShowInExplorer(UnityEngine.Object asset)
        {
            ExtWindowComands.ShowInExplorer(AssetDatabase.GetAssetPath(asset));
        }

        public static void ShowInExplorer(string itemPath)
        {
            try
            {
                itemPath = itemPath.Replace(@"/", @"\");   // explorer doesn't like front slashes
#if UNITY_EDITOR_WIN
                System.Diagnostics.Process.Start("explorer.exe", "/select," + itemPath);
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
			// @todo
#endif
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Unable to launch app: " + e.Message);
            }
        }

        /// <summary>
        /// open the folder panel, wait on output the folder path & folder name
        /// </summary>
        /// <param name="sourceFolderPath">path of the folder selected</param>
        /// <param name="sourceFolderName">name of the folder selected</param>
        /// <returns>false if abort</returns>
        public static bool OpenFolderPanel(ref string sourceFolderPath, ref string sourceFolderName)
        {
            sourceFolderPath = EditorUtility.OpenFolderPanel("Select Folder Source", "", "");
            sourceFolderName = "";

            if (sourceFolderPath.Contains(Application.dataPath))
            {
                throw new System.Exception("Cannot create a symlink to folder in your project!");
            }

            // Cancelled dialog
            if (string.IsNullOrEmpty(sourceFolderPath))
            {
                return (false);
            }

            sourceFolderName = Path.GetFileName(sourceFolderPath);

            if (string.IsNullOrEmpty(sourceFolderName))
            {
                UnityEngine.Debug.LogWarning("Couldn't deduce the folder name?");
                return (false);
            }
            return (true);
        }

        //end of class
    }
}
