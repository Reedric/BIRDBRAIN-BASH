using UnityEngine;

// No longer used: each bird's prefabs are set in its BirdData (Characters/CharacterData), which is what the
// match spawns from. Kept only so the game scenes that still have this component don't show a missing script.
public class CharacterManager : MonoBehaviour
{
    [Header("Penguin")]
    [SerializeField] private GameObject penguinKBM;
    [SerializeField] private GameObject penguinC;
    [SerializeField] private GameObject penguinAI;

    [Header("Seagull")]
    [SerializeField] private GameObject seagullKBM;
    [SerializeField] private GameObject seagullC;
    [SerializeField] private GameObject seagullAI;

    [Header("Lovebird")]
    [SerializeField] private GameObject lovebirdKBM;
    [SerializeField] private GameObject lovebirdC;
    [SerializeField] private GameObject lovebirdAI;

    [Header("Toucan_chibi")]
    [SerializeField] private GameObject toucanKBM;
    [SerializeField] private GameObject toucanC;
    [SerializeField] private GameObject toucanAI;

    [Header("Pukeko")]
    [SerializeField] private GameObject pukekoKBM;
    [SerializeField] private GameObject pukekoC;
    [SerializeField] private GameObject pukekoAI;

    [Header("Scissortail")]
    [SerializeField] private GameObject scissortailKBM;
    [SerializeField] private GameObject scissortailC;
    [SerializeField] private GameObject scissortailAI;

    [Header("Dodo")]
    [SerializeField] private GameObject dodoKBM;
    [SerializeField] private GameObject dodoC;
    [SerializeField] private GameObject dodoAI;

    [Header("Pelican")]
    [SerializeField] private GameObject pelicanKBM;
    [SerializeField] private GameObject pelicanC;
    [SerializeField] private GameObject pelicanAI;

    [Header("Chicken")]
    [SerializeField] private GameObject chickenKBM;
    [SerializeField] private GameObject chickenC;
    [SerializeField] private GameObject chickenAI;

    [Header("Ostrich")]
    [SerializeField] private GameObject ostrichKBM;
    [SerializeField] private GameObject ostrichC;
    [SerializeField] private GameObject ostrichAI;

    [Header("Owl")]
    [SerializeField] private GameObject owlKBM;
    [SerializeField] private GameObject owlC;
    [SerializeField] private GameObject owlAI;

    [Header("Kiwi")]
    [SerializeField] private GameObject kiwiKBM;
    [SerializeField] private GameObject kiwiC;
    [SerializeField] private GameObject kiwiAI;

    [Header("Crow")]
    [SerializeField] private GameObject crowKBM;
    [SerializeField] private GameObject crowC;
    [SerializeField] private GameObject crowAI;

    [Header("Eagle")]
    [SerializeField] private GameObject eagleKBM;
    [SerializeField] private GameObject eagleC;
    [SerializeField] private GameObject eagleAI;

    [Header("Macaw")]
    [SerializeField] private GameObject macawKBM;
    [SerializeField] private GameObject macawC;
    [SerializeField] private GameObject macawAI;

    [Header("Phoenix")]
    [SerializeField] private GameObject phoenixKBM;
    [SerializeField] private GameObject phoenixC;
    [SerializeField] private GameObject phoenixAI;

    [Header("31rd")]
    [SerializeField] private GameObject robopigeonKBM;
    [SerializeField] private GameObject robopigeonC;
    [SerializeField] private GameObject robopigeonAI;

    [Header("Hummingbird")]
    [SerializeField] private GameObject hummingbirdKBM;
    [SerializeField] private GameObject hummingbirdC;
    [SerializeField] private GameObject hummingbirdAI;

    [Header("ShimaEnaga")]
    [SerializeField] private GameObject shimaenagaKBM;
    [SerializeField] private GameObject shimaenagaC;
    [SerializeField] private GameObject shimaenagaAI;

    [HideInInspector] public GameObject PenguinKBM => penguinKBM;
    [HideInInspector] public GameObject PenguinC => penguinC;
    [HideInInspector] public GameObject PenguinAI => penguinAI;
    [HideInInspector] public GameObject SeagullKBM => seagullKBM;
    [HideInInspector] public GameObject SeagullC => seagullC;
    [HideInInspector] public GameObject SeagullAI => seagullAI;
    [HideInInspector] public GameObject LovebirdKBM => lovebirdKBM;
    [HideInInspector] public GameObject LovebirdC => lovebirdC;
    [HideInInspector] public GameObject LovebirdAI => lovebirdAI;
    [HideInInspector] public GameObject ToucanKBM => toucanKBM;
    [HideInInspector] public GameObject ToucanC => toucanC;
    [HideInInspector] public GameObject ToucanAI => toucanAI;
    [HideInInspector] public GameObject PukekoKBM => pukekoKBM;
    [HideInInspector] public GameObject PukekoC => pukekoC;
    [HideInInspector] public GameObject PukekoAI => pukekoAI;
    [HideInInspector] public GameObject ScissortailKBM => scissortailKBM;
    [HideInInspector] public GameObject ScissortailC => scissortailC;
    [HideInInspector] public GameObject ScissortailAI => scissortailAI;
    [HideInInspector] public GameObject DodoKBM => dodoKBM;
    [HideInInspector] public GameObject DodoC => dodoC;
    [HideInInspector] public GameObject DodoAI => dodoAI;

    [HideInInspector] public GameObject PelicanKBM => pelicanKBM;
    [HideInInspector] public GameObject PelicanC => pelicanC;
    [HideInInspector] public GameObject PelicanAI => pelicanAI;

    [HideInInspector] public GameObject ChickenKBM => chickenKBM;
    [HideInInspector] public GameObject ChickenC => chickenC;
    [HideInInspector] public GameObject ChickenAI => chickenAI;

    [HideInInspector] public GameObject OstrichKBM => ostrichKBM;
    [HideInInspector] public GameObject OstrichC => ostrichC;
    [HideInInspector] public GameObject OstrichAI => ostrichAI;

    [HideInInspector] public GameObject OwlKBM => owlKBM;
    [HideInInspector] public GameObject OwlC => owlC;
    [HideInInspector] public GameObject OwlAI => owlAI;

    [HideInInspector] public GameObject KiwiKBM => kiwiKBM;
    [HideInInspector] public GameObject KiwiC => kiwiC;
    [HideInInspector] public GameObject KiwiAI => kiwiAI;

    [HideInInspector] public GameObject CrowKBM => crowKBM;
    [HideInInspector] public GameObject CrowC => crowC;
    [HideInInspector] public GameObject CrowAI => crowAI;

    [HideInInspector] public GameObject EagleKBM => eagleKBM;
    [HideInInspector] public GameObject EagleC => eagleC;
    [HideInInspector] public GameObject EagleAI => eagleAI;

    [HideInInspector] public GameObject MacawKBM => macawKBM;
    [HideInInspector] public GameObject MacawC => macawC;
    [HideInInspector] public GameObject MacawAI => macawAI;
    [HideInInspector] public GameObject PhoenixKBM => phoenixKBM;
    [HideInInspector] public GameObject PhoenixC => phoenixC;
    [HideInInspector] public GameObject PhoenixAI => phoenixAI;
    [HideInInspector] public GameObject RobopigeonKBM => robopigeonKBM;
    [HideInInspector] public GameObject RobopigeonC => robopigeonC;
    [HideInInspector] public GameObject RobopigeonAI => robopigeonAI;
    [HideInInspector] public GameObject HummingbirdKBM => hummingbirdKBM;
    [HideInInspector] public GameObject HummingbirdC => hummingbirdC;
    [HideInInspector] public GameObject HummingbirdAI => hummingbirdAI;
    [HideInInspector] public GameObject ShimaenagaKBM => shimaenagaKBM;
    [HideInInspector] public GameObject ShimaenagaC => shimaenagaC;
    [HideInInspector] public GameObject ShimaenagaAI => shimaenagaAI;
}
