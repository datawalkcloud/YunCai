
# AssistCombineRowDto


## Properties

Name | Type
------------ | -------------
`kind` | number
`accountCode` | string
`accountName` | string
`primaryCode` | string
`primaryName` | string
`secondaryCode` | string
`secondaryName` | string
`openingDebit` | number
`openingCredit` | number
`periodDebit` | number
`periodCredit` | number
`endingDebit` | number
`endingCredit` | number
`openingQty` | number
`periodInQty` | number
`periodOutQty` | number
`endingQty` | number

## Example

```typescript
import type { AssistCombineRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "kind": null,
  "accountCode": null,
  "accountName": null,
  "primaryCode": null,
  "primaryName": null,
  "secondaryCode": null,
  "secondaryName": null,
  "openingDebit": null,
  "openingCredit": null,
  "periodDebit": null,
  "periodCredit": null,
  "endingDebit": null,
  "endingCredit": null,
  "openingQty": null,
  "periodInQty": null,
  "periodOutQty": null,
  "endingQty": null,
} satisfies AssistCombineRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssistCombineRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


