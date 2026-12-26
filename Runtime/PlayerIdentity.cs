using System;
using UnityEngine;

namespace Elora.SDK.YooKassa
{
    public class PlayerIdentity
    {
        private const string Key = "elorasdk.yookassa.player";

        public string Id
        {
            get
            {
                string id = PlayerPrefs.GetString(Key, "");

                if (id.Length == 0)
                {
                    id = Guid.NewGuid().ToString("N");
                    PlayerPrefs.SetString(Key, id);
                    PlayerPrefs.Save();
                }

                return id;
            }
        }
    }
}
