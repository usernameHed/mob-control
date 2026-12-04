using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;


namespace UnityEssentials.BuildSetup.Extensions
{
    public interface IPreBuildCleanUp
    {
        void PreBuildCleanUp();
    }
}
