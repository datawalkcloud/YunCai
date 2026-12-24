
# RecognitionInvoiceItem


## Properties

Name | Type
------------ | -------------
`clientId` | string
`format` | string
`invoiceType` | string
`invoiceCode` | string
`invoiceNo` | string
`issueDate` | Date
`inputDate` | Date
`buyer` | [PartyDto](PartyDto.md)
`seller` | [PartyDto](PartyDto.md)
`totals` | [TotalsDto](TotalsDto.md)
`lines` | [Array&lt;RecognitionLineItem&gt;](RecognitionLineItem.md)
`confirmations` | Array&lt;string&gt;
`remark` | string
`bizType` | string

## Example

```typescript
import type { RecognitionInvoiceItem } from ''

// TODO: Update the object below with actual values
const example = {
  "clientId": null,
  "format": null,
  "invoiceType": null,
  "invoiceCode": null,
  "invoiceNo": null,
  "issueDate": null,
  "inputDate": null,
  "buyer": null,
  "seller": null,
  "totals": null,
  "lines": null,
  "confirmations": null,
  "remark": null,
  "bizType": null,
} satisfies RecognitionInvoiceItem

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as RecognitionInvoiceItem
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


