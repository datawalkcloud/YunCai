
# InvoiceOffsetSuggestionDto


## Properties

Name | Type
------------ | -------------
`realInvoiceId` | string
`realInvoiceNo` | string
`partnerName` | string
`issueDate` | Date
`totalWithTax` | number
`candidates` | [Array&lt;UninvoicedMatchDto&gt;](UninvoicedMatchDto.md)

## Example

```typescript
import type { InvoiceOffsetSuggestionDto } from ''

// TODO: Update the object below with actual values
const example = {
  "realInvoiceId": null,
  "realInvoiceNo": null,
  "partnerName": null,
  "issueDate": null,
  "totalWithTax": null,
  "candidates": null,
} satisfies InvoiceOffsetSuggestionDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InvoiceOffsetSuggestionDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


