using System.Numerics;
using System.Runtime.CompilerServices;

namespace Dalamud.Bindings.ImGui
{
    public enum ImGuiWindowFlags { None = 0 }
    public enum ImGuiComboFlags { None = 0 }
    public enum ImGuiCond { None = 0 }
    public enum ImGuiInputTextFlags { None = 0 }
    public enum ImGuiSelectableFlags { None = 0 }
    public enum ImGuiSliderFlags { None = 0 }
    public enum ImGuiStyleVar { None = 0 }
    public enum ImGuiTabBarFlags { None = 0 }
    public enum ImGuiTabItemFlags { None = 0 }

    public struct ImTextureID { public ulong Handle; }
    public struct ImFontPtr { public nint Handle; }

    public struct ImGuiIOPtr
    {
        private static Vector2 _displaySize = new(1920f, 1080f);
        public ref Vector2 DisplaySize => ref _displaySize;
    }

    public struct ImDrawListPtr
    {
        public void AddImage(ImTextureID textureId, Vector2 pMin, Vector2 pMax, Vector2 uvMin, Vector2 uvMax, uint col) { }
        public void AddText(ImFontPtr font, float fontSize, Vector2 pos, uint col, ImU8String text, float wrapWidth = 0f) { }
    }

    [InterpolatedStringHandler]
    public struct ImU8String
    {
        public string? Value;
        public ImU8String(int literalLength, int formattedCount) { Value = string.Empty; }
        public void AppendLiteral(string s) { }
        public void AppendFormatted<T>(T value) { }
        public void AppendFormatted<T>(T value, string? format) { }
        public static implicit operator ImU8String(string? s) => new() { Value = s };
    }

    public static class ImGui
    {
        public delegate int ImGuiInputTextCallbackDelegate(nint data);

        public static bool Begin(ImU8String name, ImGuiWindowFlags flags = default) => false;
        public static void End() { }
        public static bool BeginCombo(ImU8String label, ImU8String previewValue, ImGuiComboFlags flags = default) => false;
        public static void EndCombo() { }
        public static bool BeginTabBar(ImU8String strId, ImGuiTabBarFlags flags = default) => false;
        public static void EndTabBar() { }
        public static bool BeginTabItem(ImU8String label, ImGuiTabItemFlags flags = default) => false;
        public static void EndTabItem() { }
        public static bool Button(ImU8String label, Vector2 size = default) => false;
        public static bool Checkbox(ImU8String label, ref bool v) => false;
        public static bool Combo(ImU8String label, ref int currentItem, ImU8String itemsSeparatedByZeros, int popupMaxHeightInItems = -1) => false;
        public static bool InputFloat(ImU8String label, ref float v, float step = 0f, float stepFast = 0f, ImU8String format = default, ImGuiInputTextFlags flags = default) => false;
        public static bool InputInt(ImU8String label, ref int v, int step = 1, int stepFast = 100, ImU8String format = default, ImGuiInputTextFlags flags = default) => false;
        public static bool InputText(ImU8String label, ref string input, int maxLength, ImGuiInputTextFlags flags = default, ImGuiInputTextCallbackDelegate? callback = null) => false;
        public static bool Selectable(ImU8String label, bool selected = false, ImGuiSelectableFlags flags = default, Vector2 size = default) => false;
        public static bool SliderFloat(ImU8String label, ref float v, float vMin, float vMax, ImU8String format = default, ImGuiSliderFlags flags = default) => false;
        public static float GetFontSize() => 14f;
        public static ImDrawListPtr GetWindowDrawList() => default;
        public static ImFontPtr GetFont() => default;
        public static ImGuiIOPtr GetIO() => default;
        public static Vector2 CalcTextSize(ImU8String text, bool hideTextAfterDoubleHash = false, float wrapWidth = -1f) => Vector2.Zero;
        public static Vector2 GetWindowPos() => Vector2.Zero;
        public static void BeginDisabled(bool disabled = true) { }
        public static void EndDisabled() { }
        public static void Dummy(Vector2 size) { }
        public static void Image(ImTextureID textureId, Vector2 imageSize) { }
        public static void PopStyleVar() { }
        public static void PushStyleVar(ImGuiStyleVar idx, Vector2 val) { }
        public static void SameLine() { }
        public static void Separator() { }
        public static void SetClipboardText(ImU8String text) { }
        public static void SetItemDefaultFocus() { }
        public static void SetNextItemWidth(float itemWidth) { }
        public static void SetNextWindowBgAlpha(float alpha) { }
        public static void SetNextWindowPos(Vector2 pos, ImGuiCond cond = default) { }
        public static void SetNextWindowSize(Vector2 size) { }
        public static void Text(ImU8String text) { }
        public static void TextColored(in Vector4 col, ImU8String text) { }
        public static void TextDisabled(ImU8String text) { }
        public static void TextUnformatted(ImU8String text) { }
        public static void TextWrapped(ImU8String text) { }
    }
}
