using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ActionManager : MonoBehaviour
{

    [SerializeField]
    private GameObject Submit, Wait,Confirm,Tempelate_People,Tempelate_Debires,Tempelate_Building,Tempelate_Communication_Loss,Tempelate_Fires,Tempelate_Hazardous_Material; 
    
    [SerializeField, ReadOnly]
    private GameObject ActiveIcon;

    //private string CurrentResource = "";

    // Start is called before the first frame update
    void Start()
    {
        TurnOffAll();

    }

    public void SubmitAction()
    {
        if (ActiveIcon == null)
            return;

        GameObject managerObject =
            GameObject.Find("GameManager");

        if (managerObject == null)
            return;

        ResourceArrivalManager arrivalManager =
            managerObject.GetComponent<ResourceArrivalManager>();

        if (arrivalManager == null)
            return;

        arrivalManager.RequestResolveInjuct(
            ActiveIcon.name//, CurrentResource
        );
        TurnOffAll();
    }
    public void SetActiveIcon(GameObject curentIcon) { ActiveIcon = curentIcon; }

    public void TurnOffAll()
    {
        foreach (Transform i in this.transform)
        {
            i.gameObject.SetActive(false);
        }
    }


    public void SelectOpA() {

        TurnOffAll();
        TurnOnSubmit();
    }

    public void SelectOpB() { 
        TurnOffAll(); 
    }
    
    public void SelectOpC() { 
        TurnOffAll(); 
    }

    public void TurnOnTempelate() {
        TurnOffAll();

        GameObject TempelateA;
        switch (ActiveIcon.GetComponent<ElementAttributes>().type)
        {
            case ElementType.People:
                Debug.Log("Injuct is people");
                TempelateA = Tempelate_People;
                break;

            case ElementType.Debris:
                Debug.Log("Injuct is Debris");
                TempelateA = Tempelate_Debires;
                break;

            case ElementType.Building:
                Debug.Log("Injuct is Building");
                TempelateA = Tempelate_Building;
                break;
            // ADDED new inject types
            case ElementType.Communication_Loss:
                Debug.Log("Injuct is Communication_Loss");
                TempelateA = Tempelate_Communication_Loss;
                break;

            case ElementType.Fires:
                Debug.Log("Injuct is Fires");
                TempelateA = Tempelate_Fires;
                break;

            case ElementType.Hazardous_Material:
                Debug.Log("Injuct is Hazardous_Material");
                TempelateA = Tempelate_Hazardous_Material;
                break;

            default:
                Debug.Log("Invalid option");
                TempelateA = null;
                break;
        }

        if (TempelateA == null) { Debug.LogError("No Valid Action Tempelate"); return; }
        //Turn on Tempelate, then based on icon type need to decide which tempelate
        TempelateA.SetActive(true);
        Toggle[] Toggles = TempelateA.GetComponentsInChildren<Toggle>();
        foreach (Toggle i in Toggles) { i.isOn = false;}
        
    }


    public void TurnOnConfirm()
    {
        TurnOffAll();
        Confirm.SetActive(true);
    }

    public void TurnOnSubmit()
    {
       // TurnOffAll();

        Submit.SetActive(true);
    }
    public void TurnOnWait()
    {
        TurnOffAll();
        Wait.SetActive(true);
    }

    // Update is called once per frame
    void Update()
    {

    }
}
