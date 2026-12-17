
# SaveUninvoicedDocRequest


## Properties

Name | Type
------------ | -------------
`direction` | number
`taxTreatment` | number
`inputDate` | Date
`bizDate` | Date
`taxPeriod` | number
`counterparty` | string
`evidenceType` | string
`evidenceNo` | string
`bizType` | string
`remark` | string
`lines` | [Array&lt;SaveUninvoicedLineRequest&gt;](SaveUninvoicedLineRequest.md)

## Example

```typescript
import type { SaveUninvoicedDocRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "direction": null,
  "taxTreatment": null,
  "inputDate": null,
  "bizDate": null,
  "taxPeriod": null,
  "counterparty": null,
  "evidenceType": null,
  "evidenceNo": null,
  "bizType": null,
  "remark": null,
  "lines": null,
} satisfies SaveUninvoicedDocRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as SaveUninvoicedDocRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


