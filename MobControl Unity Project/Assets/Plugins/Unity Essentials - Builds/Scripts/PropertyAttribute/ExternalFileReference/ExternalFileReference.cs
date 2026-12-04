using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEssentials.BuildSetup.PropertyAttribute.file
{
    /// <summary>
    /// Represent a folder reference
    /// </summary>
    [Serializable]
    public class ExternalFileReference
    {
        public string RelativePath;
    }
}