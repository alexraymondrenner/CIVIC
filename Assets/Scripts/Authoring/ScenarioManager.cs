using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.IO;

[System.Serializable]
public class SimulationData
{
    // Simulation settings
    //public float totalTime;
    public float v_h_Time;
    public float v_d_Time;

    // All element data
    public List<ElementData> elements = new List<ElementData>();
}

public class ScenarioManager : MonoBehaviour
{
    [SerializeField]
    private GameObject SelectedElement, EventTiming, RoleAssigned, TimeResolve,  H_Time, D_Time,AddedElements,Info_panel;//TotalTime,
    [SerializeField]
    private string CurrentInjectID;
    public float  v_H_Time, v_D_Time;//v_TotalTime,


    public void SetActiveElement(string injectID)
    {
        ElementData injectData = UserDataManager.Instance.GetData(injectID);

        SelectedElement.GetComponent<TMP_Text>().text = injectData.type.ToString();

        CurrentInjectID = injectID;
        RefereshInfoPanel();
        //UpdateElementValue();
    }

    private void RefereshInfoPanel() {


        TMP_InputField timing = EventTiming.GetComponent<TMP_InputField>();
        timing.text=UserDataManager.Instance.GetValue(CurrentInjectID, "Event Timing");

        TMP_Dropdown roleassigned = RoleAssigned.GetComponent<TMP_Dropdown>();

        string role= UserDataManager.Instance.GetValue(CurrentInjectID, "Correct Resource");
        int index = roleassigned.options.FindIndex(option => option.text == role);
        roleassigned.SetValueWithoutNotify(index);

        TMP_InputField timeresolve = TimeResolve.GetComponent<TMP_InputField>();
        timeresolve.text= UserDataManager.Instance.GetValue(CurrentInjectID, "TimeResolve");
    }


    public void UpdateElementValue()
    {

        //Event Timing
        TMP_InputField timing = EventTiming.GetComponent<TMP_InputField>();
        UserDataManager.Instance.SetValue(CurrentInjectID, "Event Timing", timing.text);

        //Role Assigned
        TMP_Dropdown roleassigned = RoleAssigned.GetComponent<TMP_Dropdown>();
        UserDataManager.Instance.SetValue(CurrentInjectID, "Correct Resource", roleassigned.options[roleassigned.value].text);
        UserDataManager.Instance.SetValue(CurrentInjectID, "Target To", roleassigned.options[roleassigned.value].text);

        //Time Resolve
        TMP_InputField timeresolve = TimeResolve.GetComponent<TMP_InputField>();
        UserDataManager.Instance.SetValue(CurrentInjectID, "TimeResolve", timeresolve.text);

    }

    public void UpdateSenarioValue()
    {
        //v_TotalTime = float.TryParse(TotalTime.GetComponent<TMP_InputField>().text, out float result) ? result : 0f;

        v_H_Time = float.TryParse(H_Time.GetComponent<TMP_InputField>().text, out float resultH) ? resultH : 0f;

        v_D_Time = float.TryParse(D_Time.GetComponent<TMP_InputField>().text, out float resultD) ? resultD : 0f;
        //this.GetComponent<AuthoringTimeManager>().SetDuration(v_TotalTime * 60f);
        this.GetComponent<AuthoringTimeManager>().SetTimeEvent("HV",v_H_Time * 60f);
        this.GetComponent<AuthoringTimeManager>().SetTimeEvent("DV",v_D_Time * 60f);
    }

    public void ExportSimulation()
    {
        SimulationData data = new SimulationData();

        //data.totalTime = v_TotalTime;
        data.v_h_Time = v_H_Time;
        data.v_d_Time = v_D_Time;

        foreach (Transform i in AddedElements.transform) {
            data.elements.Add(UserDataManager.Instance.GetData(i.name));
        }

        // Convert to JSON
        string json = JsonUtility.ToJson(data, true);

        // Save file
        string path = Path.Combine(
            Application.persistentDataPath,
            "SimulationData.json"
        );

        File.WriteAllText(path, json);

        Debug.Log("Simulation exported to: " + path);
    }

}
