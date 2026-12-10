using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using LowDefMustard.Control;
using LowDefMustard.Zones;
using LowDefMustard.Utils;
using LowDefMustard.Localization;
using Frankie.Core;
using Frankie.Control;
using Frankie.Saving;
using Frankie.Speech.UI;
using Frankie.Stats;
using Frankie.Zones;
using Frankie.Utils.Localization;

namespace Frankie.Menu.UI
{
    public class NameScreenOrchestrator : MonoBehaviour, ILocalizable, ICharacterPrefabUser
    {
        [Header("Controller")]
        [SerializeField] private MainMenuController mainMenuController;
        [Header("Tunables")]
        [SerializeField][SimpleLocalizedString(LocalizationTableType.UI, true)] private LocalizedString startingMessage;
        [SerializeField] private List<PlayerQuestion> questions = new();
        [Header("Prefabs")]
        [SerializeField] private DialogueBox dialogueBoxPrefab;
        [Header("Hookups")]
        [SerializeField] private Transform namingPanel;
        [SerializeField] private Transform frameFlavourPanel;
        [SerializeField] private Transform namingConfirmPanel;

        // State
        private NameScreenState nameScreenState = NameScreenState.Intro;
        private int questionIndex = 0;
        private readonly List<NameScreenAnswer> answers = new();
        
        // Events
        public event Action<NameScreenState, PlayerQuestion> stateChanged;
        
        // Localization
        public LocalizationTableType localizationTableType { get; } = LocalizationTableType.UI;
        public List<TableEntryReference> GetLocalizationEntries()
        {
            return new List<TableEntryReference>
            {
                startingMessage.TableEntryReference,
            };
        }
        
        #region UnityMethods
        private void Awake()
        {
            SetState(NameScreenState.Intro);
        }

        private void Start()
        {
            CharacterPrefabCache.StartPreload(GetCharactersToPreload()); // The questions' characters ~ ready by the time each question shows them
        }
        #endregion
        
        #region PublicMethods
        public IEnumerable<CharacterProperties> GetCharactersToPreload() => questions.Where(question => question != null).Select(question => question.GetCharacterProperties()).Where(characterProperties => characterProperties != null);

        public bool TryGetController(out BaseController controller)
        {
            controller = mainMenuController;
            return controller != null;
        }
        
        public List<NameScreenAnswer> GetAnswers() => answers;
        public void AddAnswer(NameScreenAnswer answer) => answers.Add(answer);

        public void AdvanceState() => SetState(nameScreenState.NextClamped());

        public void ResetState()
        {
            questionIndex = 0;
            answers.Clear();
            PlayerPrefsController.SetFrameFlavourColour(Color.white);
            SetState(NameScreenState.Intro);
        }
        
        public void AdvanceNamingRoutine(string answerText)
        {
            if (!HasValidQuestion()) { SetState(NameScreenState.Confirm); return; } // Invalid state
            
            PlayerQuestion currentQuestion = questions[questionIndex];
            answers.Add(new NameScreenAnswer(currentQuestion, answerText));
            
            questionIndex++;
            SetState(HasValidQuestion() ? NameScreenState.Naming : NameScreenState.NamingComplete);
        }

        public void ConfirmAndContinue()
        {
            foreach (NameScreenAnswer answer in answers.Where(answer => answer.question != null))
            {
                switch (answer.question.questionType)
                {
                    case PlayerQuestionType.CharacterName:
                        CharacterProperties characterProperties = answer.question.optionalCharacterProperties;
                        if (characterProperties == null) { continue; }
                        PlayerPrefsController.SetCharacterName(characterProperties.GetCharacterID(), answer.answer);
                        break;
                    case PlayerQuestionType.FavouriteFood:
                        PlayerPrefsController.SetFavouriteFood(answer.answer);
                        break;
                    case PlayerQuestionType.FavouriteThing:
                        PlayerPrefsController.SetFavouriteThing(answer.answer);
                        break;
                    case PlayerQuestionType.FrameFlavour:
                        PlayerPrefsController.SetFrameFlavourColour(answer.optionalAnswerColor);
                        break;
                    default:
                        continue;
                }
            }
            
            SetState(NameScreenState.Exit);
            var sceneLoadRequest = new SceneLoadRequest(() => SaveFileManager.Save(), 0f, ReturnToConfirmOnFailedLoad);
            SceneLoader.LoadSceneByType(SceneType.New, sceneLoadRequest);
        }
        #endregion
        
        #region PrivateMethods
        private void ReturnToConfirmOnFailedLoad()
        {
            if (this == null) { return; } // The name screen went with its scene
            SetState(NameScreenState.Confirm);
        }

        private bool HasValidQuestion() => questions is { Count: > 0 } && questionIndex < questions.Count;

        private void SetState(NameScreenState setNameScreenState)
        {
            nameScreenState = setNameScreenState;
            
            namingPanel.gameObject.SetActive(setNameScreenState is NameScreenState.Naming or NameScreenState.NamingComplete);
            frameFlavourPanel.gameObject.SetActive(setNameScreenState is NameScreenState.FrameFlavouring);
            namingConfirmPanel.gameObject.SetActive(setNameScreenState is NameScreenState.Confirm);

            if (setNameScreenState == NameScreenState.Intro) { SpawnIntroDialogueBox(); }
            
            PlayerQuestion question = HasValidQuestion() ? questions[questionIndex] : null;
            if (setNameScreenState == NameScreenState.Naming && question == null) { SetState(NameScreenState.Confirm); return; } // Invalid state
            
            stateChanged?.Invoke(nameScreenState, question);
        }
        
        private void SpawnIntroDialogueBox()
        {
            DialogueBox dialogueBox = Instantiate(dialogueBoxPrefab, transform);
            dialogueBox.Setup(startingMessage.GetSafeLocalizedString());
            mainMenuController.AddInputReceiver(dialogueBox, () => SetState(NameScreenState.Naming));
        }
        #endregion
    }
}
