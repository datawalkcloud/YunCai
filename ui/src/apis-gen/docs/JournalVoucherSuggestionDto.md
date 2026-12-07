
# JournalVoucherSuggestionDto


## Properties

Name | Type
------------ | -------------
`entryId` | string
`sequence` | number
`date` | Date
`summary` | string
`income` | number
`expense` | number
`accountId` | string
`accountCode` | string
`accountName` | string
`parentLabel` | string
`reason` | string

## Example

```typescript
import type { JournalVoucherSuggestionDto } from ''

// TODO: Update the object below with actual values
const example = {
  "entryId": null,
  "sequence": null,
  "date": null,
  "summary": null,
  "income": null,
  "expense": null,
  "accountId": null,
  "accountCode": null,
  "accountName": null,
  "parentLabel": null,
  "reason": null,
} satisfies JournalVoucherSuggestionDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as JournalVoucherSuggestionDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


