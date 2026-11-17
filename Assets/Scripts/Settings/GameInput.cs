using UnityEngine.InputSystem;

namespace DeadFlock.Settings
{
    /// <summary>
    /// 플레이어가 바꿀 수 있는 조작키. 게임 코드에서는 GameInput.HeadTilt.WasPressedThisFrame()처럼 쓴다.
    /// 기본 키는 Q, 바꾼 키는 GameSettings에 저장된다.
    /// </summary>
    public static class GameInput
    {
        static InputAction headTilt;

        /// <summary>고개 기울이기 (15°, 2초 유지).</summary>
        public static InputAction HeadTilt
        {
            get
            {
                if (headTilt == null)
                {
                    headTilt = new InputAction("HeadTilt", InputActionType.Button, GameSettings.DefaultHeadTiltBinding);
                    string saved = GameSettings.HeadTiltBinding;
                    if (saved != GameSettings.DefaultHeadTiltBinding)
                        headTilt.ApplyBindingOverride(0, saved);
                    headTilt.Enable();
                }
                return headTilt;
            }
        }

        public static string HeadTiltPath => HeadTilt.bindings[0].effectivePath;

        /// <summary>리바인딩이 끝난 뒤 현재 키를 저장한다.</summary>
        public static void SaveHeadTilt() => GameSettings.HeadTiltBinding = HeadTiltPath;

        public static void ResetHeadTilt()
        {
            HeadTilt.RemoveAllBindingOverrides();
            GameSettings.HeadTiltBinding = GameSettings.DefaultHeadTiltBinding;
        }

        /// <summary>"&lt;Keyboard&gt;/leftShift" → "Left Shift"처럼 화면에 보여줄 이름.</summary>
        public static string DisplayName(string path) =>
            InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
    }
}
