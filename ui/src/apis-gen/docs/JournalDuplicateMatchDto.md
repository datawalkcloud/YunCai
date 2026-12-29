
# JournalDuplicateMatchDto


## Properties

Name | Type
------------ | -------------
`journalId` | string
`journalName` | string
`entryId` | string
`date` | Date
`summary` | string
`income` | number
`expense` | number
`voucherId` | string
`voucherNo` | string

## Example

```typescript
import type { JournalDuplicateMatchDto } from ''

// TODO: Update the object below with actual values
const example = {
  "journalId": null,
  "journalName": null,
  "entryId": null,
  "date": null,
  "summary": null,
  "income": null,
  "expense": null,
  "voucherId": null,
  "voucherNo": null,
} satisfies JournalDuplicateMatchDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as JournalDuplicateMatchDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


