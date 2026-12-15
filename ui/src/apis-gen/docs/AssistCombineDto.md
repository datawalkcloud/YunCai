
# AssistCombineDto


## Properties

Name | Type
------------ | -------------
`meta` | [LedgerMetaDto](LedgerMetaDto.md)
`assistTypeText` | string
`secondaryAssistTypeText` | string
`showAccount` | boolean
`showPrimaryTotal` | boolean
`showQtyAmount` | boolean
`rows` | [Array&lt;AssistCombineRowDto&gt;](AssistCombineRowDto.md)
`totalOpeningDebit` | number
`totalOpeningCredit` | number
`totalPeriodDebit` | number
`totalPeriodCredit` | number
`totalEndingDebit` | number
`totalEndingCredit` | number

## Example

```typescript
import type { AssistCombineDto } from ''

// TODO: Update the object below with actual values
const example = {
  "meta": null,
  "assistTypeText": null,
  "secondaryAssistTypeText": null,
  "showAccount": null,
  "showPrimaryTotal": null,
  "showQtyAmount": null,
  "rows": null,
  "totalOpeningDebit": null,
  "totalOpeningCredit": null,
  "totalPeriodDebit": null,
  "totalPeriodCredit": null,
  "totalEndingDebit": null,
  "totalEndingCredit": null,
} satisfies AssistCombineDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssistCombineDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


