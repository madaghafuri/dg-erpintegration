using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using DgBaseService;
using DgIntegration.DgDMS;
using ISAHttpRequest.ISAIntegrationLogService;
using ISAIntegrationSetup;
using SolarisCore;
using Terrasoft.Core;

namespace DgIntegration.DgERP
{
    public class ERPService : BaseHttpRequest
    {
        public ERPService(UserConnection UserConnection) : base(UserConnection, "DTE", true)
        {
            this.UserConnection = UserConnection;
            IsMicrosoftDateFormat = false;
        }

        #region Create Customer

        public async Task<ERPSuccessResponse> CreateCustomer(List<Guid> lineDetailIds)
        {
            var newCustomer = new NewCustomer(UserConnection);
            var param = newCustomer.GetParam(lineDetailIds);
            return await CreateCustomer(param);
        }

        public async Task<ERPSuccessResponse> CreateCustomer(ERPNewCustomerRequest Param)
        {
            var logInfo = new LogInfo()
            {
                LogName = "ERP: New Customer",
                Section = "ERP"
            };

            string endpoint = setups
                .Where(item => item.Name == "NewCustomer")
                .FirstOrDefault()?
                .EndpointUrl ?? string.Empty;

            int increment = 0;
            bool IsTokenValid = false;

            var response = new Response<IERPResponse>();
            while (increment <= 2)
            {
                var request = await DefaultRequest(HttpMethod.Post, endpoint);
                request.Content = ConvertToStringContent(Param, SolarRest.JSON);
                var res = await SendRequest<IERPResponse>(request, logInfo, new ERPResponseConverter());

                if (res.StatusCode == 401)
                {
                    increment++;
                    continue;
                }

                response = res;
                IsTokenValid = true;
                break;
            }

            if (!IsTokenValid)
            {
                throw new Exception("Please try again, token is invalid");
            }


            if (response.Body is ERPErrorResponse err)
            {
                throw new Exception($"Create Customer: {err.message}. {err.reason}");
            }

            if (response.Body == null && !string.IsNullOrEmpty(response.Message) && !response.IsSuccess)
            {
                throw new Exception($"Create Customer: {response.Message}");
            }

            return response.Body as ERPSuccessResponse;
        }
        #endregion

        #region Sales Order

        public async Task<ERPSalesOrderResponse> SalesOrder(List<Guid> lineDetailIds)
        {
            var salesOrder = new SalesOrder(UserConnection);
            var param = salesOrder.GetParam(lineDetailIds);
            return await SalesOrder(param);
        }

        public async Task<ERPSalesOrderResponse> SalesOrder(ERPSalesOrderRequest Param)
        {
            var logInfo = new LogInfo()
            {
                LogName = "ERP: Sales Order",
                Section = "ERP"
            };

            string endpoint = this.setups
                .Where(item => item.Name == "SalesOrder")
                .FirstOrDefault()?
                .EndpointUrl ?? string.Empty;

            var response = new Response<IERPResponse>();
            int increment = 0;
            bool IsTokenValid = false;

            while (increment <= 2)
            {
                var request = await DefaultRequest(HttpMethod.Post, endpoint);
                request.Content = ConvertToStringContent(Param, SolarRest.JSON);
                var res = await SendRequest<IERPResponse>(request, logInfo, new ERPSalesOrderResponseConverter());

                if (res.StatusCode == 401)
                {
                    increment++;
                    continue;
                }

                response = res;
                IsTokenValid = true;
                break;
            }

            if (!IsTokenValid)
            {
                throw new Exception("Please try again, token is invalid");
            }

            if (response.Body is ERPErrorResponse err)
            {
                throw new Exception($"Sales Order: {err.message}. {err.reason}");
            }

            if (response.Body == null && !string.IsNullOrEmpty(response.Message) && !response.IsSuccess)
            {
                throw new Exception($"Sales Order: {response.Message}");
            }

            return response.Body as ERPSalesOrderResponse;
        }
        #endregion

        #region Cancel Order

        public async Task<bool> CancelOrder(string SalesOrderId)
        {
            var cancelOrder = new CancelOrder(UserConnection);
            var param = cancelOrder.GetParam(SalesOrderId);

            return await CancelOrder(param, SalesOrderId);
        }

        public async Task<bool> CancelOrder(ERPCancelOrderRequest Param, string SalesOrderId)
        {
            var logInfo = new LogInfo()
            {
                LogName = "ERP: Cancel Order",
                Section = "ERP"
            };

            string endpoint = this.setups
                .Where(item => item.Name == "CancelOrder")
                .FirstOrDefault()?
                .EndpointUrl ?? string.Empty;

            int increment = 0;
            bool IsTokenValid = false;
            var response = new Response<IERPResponse>();

            while (increment <= 2)
            {
                var request = await DefaultRequest(new HttpMethod("PATCH"), endpoint + $"/{SalesOrderId}");
                request.Content = ConvertToStringContent(Param, SolarRest.JSON);
                var res = await SendRequest<IERPResponse>(request, logInfo, new ERPCancelOrderResponseConverter());

                if (res.StatusCode == 401)
                {
                    increment++;
                    continue;
                }

                response = res;
                IsTokenValid = true;
                break;
            }

            if (!IsTokenValid)
            {
                throw new Exception("Please try again, token is invalid");
            }

            if (response.Body is ERPErrorResponse err)
            {
                throw new Exception($"Cancel Order: {err.message}. {err.reason}");
            }

            if (!response.IsSuccess && !string.IsNullOrEmpty(response.Message))
            {
                throw new Exception($"Cancel Order: {response.Message}");
            }

            return true;
        }
        #endregion

        #region Token

        public async Task<string> GetToken(string ClientId, string ClientSecret, string GrantType)
        {
            var token = new ERPToken(UserConnection);
            var data = token.GetParam(ClientId, ClientSecret, GrantType);

            return await GetToken(data);
        }

        public async Task<string> GetToken()
        {
            Setup setup = this.setups
                .Where(item => item.Name == "Token")
                .FirstOrDefault();

            var customAuth = setup?.Authentication.Custom;
            string ClientId = customAuth.FirstOrDefault(item => item.Key == "client_id")?.Value;
            string ClientSecret = customAuth.FirstOrDefault(item => item.Key == "client_secret")?.Value;
            string GrantType = customAuth.FirstOrDefault(item => item.Key == "grant_type")?.Value;

            var token = new ERPToken(UserConnection);
            var data = token.GetParam(ClientId, ClientSecret, GrantType);

            return await GetToken(data);
        }

        public async Task<string> GetToken(TokenRequest Param)
        {
            var token = new ERPToken(UserConnection);
            var tokenCache = token.GetCacheToken();
            if (!string.IsNullOrEmpty(tokenCache))
            {
                return tokenCache;
            }

            var logInfo = new LogInfo()
            {
                LogName = "DTE: Get Token",
                Section = "ERP"
            };

            Setup setup = this.setups
                .Where(item => item.Name == "Token")
                .FirstOrDefault();

            string endpoint = setup?.EndpointUrl ?? string.Empty;
            var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Content = new FormUrlEncodedContent(Param.ToDictionary());

            var response = await SendRequest<TokenResponse>(request, logInfo, new TokenResponseConverter());

            if (!response.IsSuccess && response.StatusCode >= 400 && response.StatusCode < 500 && response.Body != null)
            {
                var errorRes = response.Body as TokenErrorResponse;
                string errorResponse = $"{errorRes.error}: {errorRes.error_description}";
                throw new Exception(errorResponse);
            }

            if (!response.IsSuccess && response.Body == null)
            {
                throw new Exception(response.Message);
            }

            var successRes = response.Body as TokenSuccessResponse;
            token.UpdateCacheToken(successRes.access_token, long.Parse(successRes.expires_in.ToString()));

            return successRes.access_token;
        }
        #endregion

        public async Task<HttpRequestMessage> DefaultRequest(HttpMethod HttpMethod, string Endpoint)
        {
            var token = await GetToken();
            var tokenUtil = new Token(UserConnection);
            var request = new HttpRequestMessage(HttpMethod, Endpoint);

            string requestId = tokenUtil.RandomRequestID();

            request.Headers.Add("Accept", "application/json");
            request.Headers.Add("Authorization", "Bearer " + token);
            request.Headers.Add("X-Request-ID", requestId);

            return request;
        }

        public static void InsertLog(UserConnection userConnection, string Request, string Response, string SONumber, string Status, string APIName)
        {
            DateTime currentDate = DateTime.UtcNow;
            var MYTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Singapore Standard Time");
            var MYTime = TimeZoneInfo.ConvertTimeFromUtc(currentDate, MYTimeZone);
            var currentMYTime = MYTime.ToString("yyyy-MM-ddThh:mm:ssZ");

            var fileName = string.Format("{0}_{1}_{2}.txt", currentMYTime, APIName, SONumber);
            var log = string.Format("{0}{1}Json Request: {2}{3}{4}{5}Json Response: {6}{7}",
                currentMYTime,
                System.Environment.NewLine,
                System.Environment.NewLine,
                Request ?? string.Empty,
                System.Environment.NewLine,
                System.Environment.NewLine,
                System.Environment.NewLine,
                Response ?? string.Empty
            );

            ISAEntityHelper.EntityHelper.EntityHelper.CreateEntity(
                userConnection: userConnection,
                section: "DgUERPOrderTracking",
                values: new Dictionary<string, object>()
                {
                    {"DgAPIName", APIName},
                    {"DgFileName", fileName},
                    {"DgLogFile", log},
                    {"DgOriginalSysDocumentRef", SONumber},
                    {"DgStatus", Status},
                    {"CreatedById", userConnection.CurrentUser.ContactId}
                }
            );
        }
    }
}