// Unity stops defining DEVELOPMENT_BUILD in 6.8 and in the 7000 series, so it is only honored before then.
#if !UNITY_6000_8_OR_NEWER && !UNITY_7000_0_OR_NEWER
#define FERRYKIT_HONORS_DEVELOPMENT_BUILD
#endif

using System;
using System.Diagnostics;
using UnityEngine;

namespace FerryKit
{
    /// <summary>
    /// Logs that are compiled only into the Editor and into builds that keep diagnostics.
    /// Unity 6.6 moves diagnostics from DEVELOPMENT_BUILD to the Managed Code Variant, where logging belongs to
    /// UNITY_INCLUDE_INSTRUMENTATION (Debug, Checked, and Instrumented variants). DEVELOPMENT_BUILD is still honored
    /// until Unity stops defining it (6.8 and the 7000 series), so a development build of the default Release variant
    /// keeps logging during that transition.
    /// </summary>
    public static class DevLog
    {
#if UNITY_6000_6_OR_NEWER && FERRYKIT_HONORS_DEVELOPMENT_BUILD
#pragma warning disable UAC0009 // DEVELOPMENT_BUILD is deprecated; it is kept deliberately for the transition described above.
#endif

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
#if FERRYKIT_HONORS_DEVELOPMENT_BUILD
        [Conditional("DEVELOPMENT_BUILD")]
#endif
        [HideInCallstack]
        public static void Log(object message)
        {
            UnityEngine.Debug.Log(message);
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
#if FERRYKIT_HONORS_DEVELOPMENT_BUILD
        [Conditional("DEVELOPMENT_BUILD")]
#endif
        [HideInCallstack]
        public static void LogWarning(object message)
        {
            UnityEngine.Debug.LogWarning(message);
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
#if FERRYKIT_HONORS_DEVELOPMENT_BUILD
        [Conditional("DEVELOPMENT_BUILD")]
#endif
        [HideInCallstack]
        public static void LogError(object message)
        {
            UnityEngine.Debug.LogError(message);
        }

        [Conditional("UNITY_EDITOR"), Conditional("UNITY_INCLUDE_INSTRUMENTATION")]
#if FERRYKIT_HONORS_DEVELOPMENT_BUILD
        [Conditional("DEVELOPMENT_BUILD")]
#endif
        [HideInCallstack]
        public static void LogException(Exception e)
        {
            UnityEngine.Debug.LogException(e);
        }

#if UNITY_6000_6_OR_NEWER && FERRYKIT_HONORS_DEVELOPMENT_BUILD
#pragma warning restore UAC0009
#endif
    }
}
