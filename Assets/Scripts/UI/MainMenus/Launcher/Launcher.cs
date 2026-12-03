using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using LowDefMustard.UIBox;
using LowDefMustard.Localization;
using Frankie.Saving;
using Frankie.Stats;

namespace Frankie.Menu.UI
{
    // Scene-level menus (start, game over, game win):  UI Toolkit only, input via MainMenuController
    public abstract class Launcher : UIBox<UIBoxState>
    {
        // Tunables
        [Header("Launcher")]
        [SerializeField] private CharacterProperties nameCharacterProperties;

        // State
        private readonly List<(IUIChoice choice, LocalizedString localizedText)> localizedChoices = new();

        // Abstract
        protected abstract LauncherModel launcherModel { get; }
        protected abstract void BuildChoiceOptions();
        protected abstract void ResetMenuText();

        #region UnityMethods
        protected override void AwakeTriggered()
        {
            preventEscapeOptionExit = true;
            if (TryGetBoxView(out UIToolkitBoxView view)) { view.SetDataSource(launcherModel); }
            BuildChoiceOptions();
        }

        protected override void StartTriggered()
        {
            ResetAllTextElements();
        }
        #endregion

        #region PublicMethods
        public void ResetAllTextElements()
        {
            launcherModel.nameText = CharacterProperties.GetCharacterDisplayName(nameCharacterProperties);
            foreach ((IUIChoice choice, LocalizedString localizedText) in localizedChoices)
            {
                if (IsChoiceAlive(choice)) { choice.SetText(localizedText.GetSafeLocalizedString()); }
            }
            ResetMenuText();
        }
        #endregion

        #region ProtectedMethods
        protected void AddLocalizedMenuChoice(LocalizedString localizedText, Action action)
        {
            IUIChoice choice = AddNonDestroyChoiceOption(localizedText.GetSafeLocalizedString(), action);
            localizedChoices.Add((choice, localizedText));
        }

        protected void ReloadStartScreen()
        {
            SetActiveInput(false);
            SaveFileManager.LoadStartScene(RestoreInputOnFailedLoad);
        }

        protected void RestoreInputOnFailedLoad()
        {
            if (this == null) { return; } // The menu went with its scene
            SetActiveInput(true);
        }
        #endregion
    }
}
