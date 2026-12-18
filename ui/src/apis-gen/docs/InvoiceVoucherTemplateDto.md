
# InvoiceVoucherTemplateDto


## Properties

Name | Type
------------ | -------------
`id` | string
`name` | string
`direction` | number
`directionText` | string
`goodsKeywords` | string
`partnerKeywords` | string
`typeKeywords` | string
`counterAccountId` | string
`counterAccountCode` | string
`counterAccountName` | string
`subjectAccountId` | string
`subjectAccountCode` | string
`subjectAccountName` | string
`taxAccountId` | string
`taxAccountCode` | string
`taxAccountName` | string
`priority` | number
`isEnabled` | boolean

## Example

```typescript
import type { InvoiceVoucherTemplateDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "name": null,
  "direction": null,
  "directionText": null,
  "goodsKeywords": null,
  "partnerKeywords": null,
  "typeKeywords": null,
  "counterAccountId": null,
  "counterAccountCode": null,
  "counterAccountName": null,
  "subjectAccountId": null,
  "subjectAccountCode": null,
  "subjectAccountName": null,
  "taxAccountId": null,
  "taxAccountCode": null,
  "taxAccountName": null,
  "priority": null,
  "isEnabled": null,
} satisfies InvoiceVoucherTemplateDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as InvoiceVoucherTemplateDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


