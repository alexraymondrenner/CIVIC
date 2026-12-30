using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public class InterfaceManager : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        UserType currentRole = UserDataManager.Instance.GetUserType();
        GameObject[] objects = GameObject.FindGameObjectsWithTag("Authoring");

        foreach (GameObject obj in objects)
        {
            if (currentRole == UserType.Facilitator)
            {
                obj.SetActive(true);

            }
            else { obj.SetActive(false); }

            Debug.Log(obj.name);
        }



    }

    public void ButtonSelect() { EventSystem.current.SetSelectedGameObject(null); }

    // Update is called once per frame
    void Update()
    {
        
    }
}
