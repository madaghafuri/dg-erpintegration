using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Terrasoft.Core;
using Terrasoft.Core.Store;
using DgIntegration.DgDMS;

namespace DgIntegration.DgERP
{
    public class ERPToken
    {
        protected UserConnection UserConnection;
        protected string SessionKey = "ERP-TOKEN";
        public ERPToken(UserConnection userConnection)
        {
            this.UserConnection = userConnection;
        }

        protected bool IsExpired(DateTime time, int expire)
        {
            return DateTime.Compare(time.AddSeconds(expire), DateTime.UtcNow) <= 0;
        }

        public string GetCacheToken() {
            var TokenCache = UserConnection.SessionData.GetValue<string>(SessionKey);
            if (string.IsNullOrEmpty(TokenCache)) {
                return null;
            }

            var TokenData = JsonConvert.DeserializeObject<Dictionary<string, string>>(TokenCache);
            var time = DateTime.Parse(TokenData["modified_at"]);
            var expire = int.Parse(TokenData["expires_in"]);

            if (IsExpired(time, expire)) {
                return null;
            }

            return TokenData["access_token"];
        }

        public void UpdateCacheToken(string Token, long Expire)
        {
			var tokenData = new Dictionary<string, string>();
            tokenData["access_token"] = Token;
            tokenData["modified_at"] = DateTime.UtcNow.ToString();
            tokenData["expires_in"] = Expire.ToString();

            UserConnection.SessionData[this.SessionKey] = JsonConvert.SerializeObject(tokenData);
        }

        public virtual TokenRequest GetParam(string ClientId, string ClientSecret, string GrantType)
        {
            if(string.IsNullOrEmpty(ClientId)) {
                throw new Exception("Client Id cannot be null or empty");
            }

            if(string.IsNullOrEmpty(ClientSecret)) {
                throw new Exception("Client Secret cannot be null or empty");
            }

            if(string.IsNullOrEmpty(GrantType)) {
                throw new Exception("Grant Type cannot be null or empty");
            }

            return new TokenRequest() {
                client_id = ClientId,
                client_secret = ClientSecret,
                grant_type = GrantType
            };
        }
    }
} 