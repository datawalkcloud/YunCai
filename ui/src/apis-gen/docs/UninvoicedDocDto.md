
# UninvoicedDocDto


## Properties

Name | Type
------------ | -------------
`id` | string
`direction` | number
`directionText` | string
`taxTreatment` | number
`taxTreatmentText` | string
`inputDate` | Date
`bizDate` | Date
`taxPeriod` | number
`counterparty` | string
`evidenceType` | string
`evidenceNo` | string
`bizType` | string
`remark` | string
`source` | string
`totalAmount` | number
`totalTax` | number
`totalWithTax` | number
`voucherText` | string
`status` | number
`statusText` | string
`lines` | [Array&lt;UninvoicedLineDto&gt;](UninvoicedLineDto.md)

## Example

```typescript
import type { UninvoicedDocDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "direction": null,
  "directionText": null,
  "taxTreatment": null,
  "taxTreatmentText": null,
  "inputDate": null,
  "bizDate": null,
  "taxPeriod": null,
  "counterparty": null,
  "evidenceType": null,
  "evidenceNo": null,
  "bizType": null,
  "remark": null,
  "source": null,
  "totalAmount": null,
  "totalTax": null,
  "totalWithTax": null,
  "voucherText": null,
  "status": null,
  "statusText": null,
  "lines": null,
} satisfies UninvoicedDocDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as UninvoicedDocDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


