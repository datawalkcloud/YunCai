# AdminInsightsApi

All URIs are relative to *http://localhost:5271*

| Method | HTTP request | Description |
|------------- | ------------- | -------------|
| [**adminInsightsOverviewGet**](AdminInsightsApi.md#admininsightsoverviewget) | **GET** /admin/insights/overview |  |



## adminInsightsOverviewGet

> InsightsOverviewDto adminInsightsOverviewGet(range, refresh)



### Example

```ts
import {
  Configuration,
  AdminInsightsApi,
} from '';
import type { AdminInsightsOverviewGetRequest } from '';

async function example() {
  console.log("🚀 Testing  SDK...");
  const api = new AdminInsightsApi();

  const body = {
    // number (optional)
    range: 56,
    // boolean (optional)
    refresh: true,
  } satisfies AdminInsightsOverviewGetRequest;

  try {
    const data = await api.adminInsightsOverviewGet(body);
    console.log(data);
  } catch (error) {
    console.error(error);
  }
}

// Run the test
example().catch(console.error);
```

### Parameters


| Name | Type | Description  | Notes |
|------------- | ------------- | ------------- | -------------|
| **range** | `number` |  | [Optional] [Defaults to `7`] |
| **refresh** | `boolean` |  | [Optional] [Defaults to `false`] |

### Return type

[**InsightsOverviewDto**](InsightsOverviewDto.md)

### Authorization

No authorization required

### HTTP request headers

- **Content-Type**: Not defined
- **Accept**: `text/plain`, `application/json`, `text/json`


### HTTP response details
| Status code | Description | Response headers |
|-------------|-------------|------------------|
| **200** | OK |  -  |

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)

