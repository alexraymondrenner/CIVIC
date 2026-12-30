using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ElementManager : MonoBehaviour
{

    AuthoringTimeManager authoringTimeManager;
    [SerializeField] Transform AddedElements;

    // Start is called before the first frame update
    void Start()
    {
        authoringTimeManager = this.GetComponent<AuthoringTimeManager>();


    }

    private void RefreshElement() {

        foreach (Transform i in AddedElements) {

            //ElementData i_data= UserDataManager.Instance.GetData(i.name);
            float.TryParse(UserDataManager.Instance.GetValue(i.name, "Event Timing"), out float i_T);
            if (i_T*60 > authoringTimeManager.CurrentTime)
            {
                i.GetComponent<Image>().color = new Color(0.3f, 0.3f, 0.3f, 1f);

            }
            else
            { i.GetComponent<Image>().color = new Color(1f, 1f, 1f, 1f); }

        }
    
    
    }


    // Update is called once per frame
    void Update()
    {
        RefreshElement();
    }
}
