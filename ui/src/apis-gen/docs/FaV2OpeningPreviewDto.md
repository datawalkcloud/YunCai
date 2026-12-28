
# FaV2OpeningPreviewDto


## Properties

Name | Type
------------ | -------------
`batchId` | string
`revision` | number
`startPeriod` | number
`asOf` | number
`asOfDate` | Date
`canWriteGl` | boolean
`sourceToken` | string
`lines` | [Array&lt;FaV2BalanceLineDto&gt;](FaV2BalanceLineDto.md)
`cardCount` | number
`cardCostTotal` | number
`cardAccumTotal` | number
`cardImpairTotal` | number
`anomalies` | [Array&lt;FaV2RowError&gt;](FaV2RowError.md)
`cards` | [Array&lt;FaV2OpeningCardInput&gt;](FaV2OpeningCardInput.md)
`confirmed` | boolean
`accountSetStartPeriod` | number

## Example

```typescript
import type { FaV2OpeningPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "batchId": null,
  "revision": null,
  "startPeriod": null,
  "asOf": null,
  "asOfDate": null,
  "canWriteGl": null,
  "sourceToken": null,
  "lines": null,
  "cardCount": null,
  "cardCostTotal": null,
  "cardAccumTotal": null,
  "cardImpairTotal": null,
  "anomalies": null,
  "cards": null,
  "confirmed": null,
  "accountSetStartPeriod": null,
} satisfies FaV2OpeningPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2OpeningPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


