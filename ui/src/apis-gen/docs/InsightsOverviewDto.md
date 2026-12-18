
# InsightsOverviewDto


## Properties

Name | Type
------------ | -------------
`rangeDays` | number
`generatedAt` | Date
`summary` | [InsightsSummaryDto](InsightsSummaryDto.md)
`activationFunnel` | [InsightsFunnelDto](InsightsFunnelDto.md)
`support` | [InsightsSupportDto](InsightsSupportDto.md)
`taxUsage` | [InsightsTaxUsageDto](InsightsTaxUsageDto.md)
`closingHealth` | [InsightsClosingHealthDto](InsightsClosingHealthDto.md)
`composition` | [InsightsCompositionDto](InsightsCompositionDto.md)
`userGrowth` | [Array&lt;InsightsGrowthPointDto&gt;](InsightsGrowthPointDto.md)
`tenantGrowth` | [Array&lt;InsightsGrowthPointDto&gt;](InsightsGrowthPointDto.md)
`userActivity` | [Array&lt;InsightsActivityPointDto&gt;](InsightsActivityPointDto.md)
`voucherVolume` | [Array&lt;InsightsVoucherPointDto&gt;](InsightsVoucherPointDto.md)
`retention` | [Array&lt;InsightsRetentionPointDto&gt;](InsightsRetentionPointDto.md)
`activityByHour` | [Array&lt;InsightsNameValueDto&gt;](InsightsNameValueDto.md)
`featureUsage` | [Array&lt;InsightsFeatureUsageDto&gt;](InsightsFeatureUsageDto.md)
`topTenants` | [Array&lt;InsightsTenantRankDto&gt;](InsightsTenantRankDto.md)

## Example

```typescript
import type { InsightsOverviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "rangeDays": null,
  "generatedAt": null,
  "summary": null,
  "activationFunnel": null,
  "support": null,
  "taxUsage": null,
  "closingHealth": null,
  "composition": null,
  "userGrowth": null,
  "tenantGrowth": null,
  "userActivity": null,
  "voucherVolume": null,
  "retention": null,
  "activityByHour": null,
  "featureUsage": null,
  "topTenants": null,
} satisfies InsightsOverviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InsightsOverviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


