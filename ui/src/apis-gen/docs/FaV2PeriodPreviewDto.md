
# FaV2PeriodPreviewDto


## Properties

Name | Type
------------ | -------------
`period` | number
`inputRevision` | number
`expectedCount` | number
`zeroCount` | number
`totalCharge` | number
`lines` | [Array&lt;FaV2PeriodPreviewLineDto&gt;](FaV2PeriodPreviewLineDto.md)
`workloads` | [Array&lt;FaV2WorkloadResultItem&gt;](FaV2WorkloadResultItem.md)
`blockingErrors` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)

## Example

```typescript
import type { FaV2PeriodPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "period": null,
  "inputRevision": null,
  "expectedCount": null,
  "zeroCount": null,
  "totalCharge": null,
  "lines": null,
  "workloads": null,
  "blockingErrors": null,
} satisfies FaV2PeriodPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2PeriodPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


