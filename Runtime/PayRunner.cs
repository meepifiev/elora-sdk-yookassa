using UnityEngine;

namespace Elora.SDK.YooKassa
{
    public class PayRunner : MonoBehaviour
    {
        private static PayRunner _instance;
        private PurchaseWatch _watch;

        public static void Run(PurchaseWatch watch)
        {
            if (_instance == null)
            {
                GameObject host = new GameObject("Elora SDK YooKassa") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(host);
                _instance = host.AddComponent<PayRunner>();
            }

            _instance._watch = watch;
        }

        private void Update()
        {
            if (_watch == null)
            {
                return;
            }

            _watch.Tick(Time.unscaledDeltaTime);

            if (_watch.IsFinished)
            {
                _watch = null;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            Notify(paused == false);
        }

        private void OnApplicationFocus(bool focused)
        {
            Notify(focused);
        }

        private void Notify(bool inGame)
        {
            if (_watch == null)
            {
                return;
            }

            if (inGame)
            {
                _watch.Return();
            }
            else
            {
                _watch.Leave();
            }
        }
    }
}
