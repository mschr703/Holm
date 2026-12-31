// Modified for Holm Local by mschr703 (2026).
using System;
using System.Runtime.InteropServices;

namespace Holm.Platform.Windows;

/// <summary>
/// Subset of UIAutomationClient.h shared by the read-only usage meter and the opt-in Discord call tab.
/// Unused methods reserve the SDK's vtable slots. No focus changes or keyboard input.
/// </summary>
internal static class DesktopControls
{
    internal const int Descendants = 4, MatchSubstring = 2;
    internal const int ControlType = 30003, Name = 30005, RangeValue = 30047, RangeMinimum = 30049, RangeMaximum = 30050;
    internal const int Button = 50000, ProgressBar = 50012, Text = 50020;

    [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")]
    internal class Automation8 { }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAutomation
    {
        void CompareElements(); void CompareRuntimeIds(); void GetRootElement();
        IElement ElementFromHandle(IntPtr window);
        void ElementFromPoint(); void GetFocusedElement(); void GetRootElementBuildCache();
        void ElementFromHandleBuildCache(); void ElementFromPointBuildCache(); void GetFocusedElementBuildCache();
        void CreateTreeWalker();
        IWalker ControlViewWalker();
        void ContentViewWalker(); void RawViewWalker(); void RawViewCondition(); void ControlViewCondition();
        void ContentViewCondition(); void CreateCacheRequest(); void CreateTrueCondition(); void CreateFalseCondition();
        void CreatePropertyCondition();
        ICondition Property(int property, [MarshalAs(UnmanagedType.Struct)] object value, int flags = 0);
        ICondition And(ICondition left, ICondition right);
        void CreateAndConditionFromArray(); void CreateAndConditionFromNativeArray();
        ICondition Or(ICondition left, ICondition right);
    }

    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICondition { }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IElement
    {
        void SetFocus(); void GetRuntimeId(); void FindFirst();
        IElements FindAll(int scope, ICondition condition);
        void FindFirstBuildCache(); void FindAllBuildCache(); void BuildUpdatedCache();
        [return: MarshalAs(UnmanagedType.Struct)] object? Value(int property);
        void GetCurrentPropertyValueEx(); void GetCachedPropertyValue(); void GetCachedPropertyValueEx();
        void GetCurrentPatternAs(); void GetCachedPatternAs();
        [return: MarshalAs(UnmanagedType.IUnknown)] object? GetCurrentPattern(int id);
    }

    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IElements
    {
        int Length();
        IElement GetElement(int index);
    }

    [ComImport, Guid("4042c624-389c-4afc-a630-9df854a541fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWalker
    {
        IElement? GetParentElement(IElement element);
        void GetFirstChildElement(); void GetLastChildElement(); void GetNextSiblingElement();
        IElement? GetPreviousSiblingElement(IElement element);
    }
}
