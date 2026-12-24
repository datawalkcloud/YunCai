
# RecognitionLineItem


## Properties

Name | Type
------------ | -------------
`goodsName` | string
`amount` | string
`taxRate` | string
`taxAmount` | string
`spec` | string
`unit` | string
`quantity` | string

## Example

```typescript
import type { RecognitionLineItem } from ''

// TODO: Update the object below with actual values
const example = {
  "goodsName": null,
  "amount": null,
  "taxRate": null,
  "taxAmount": null,
  "spec": null,
  "unit": null,
  "quantity": null,
} satisfies RecognitionLineItem

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as RecognitionLineItem
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


