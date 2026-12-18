
# JournalEntryRequest


## Properties

Name | Type
------------ | -------------
`date` | Date
`summary` | string
`category` | string
`counterparty` | string
`project` | string
`department` | string
`settlementMethod` | string
`billNo` | string
`transactionNo` | string
`remark` | string
`source` | string
`income` | number
`expense` | number

## Example

```typescript
import type { JournalEntryRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "date": null,
  "summary": null,
  "category": null,
  "counterparty": null,
  "project": null,
  "department": null,
  "settlementMethod": null,
  "billNo": null,
  "transactionNo": null,
  "remark": null,
  "source": null,
  "income": null,
  "expense": null,
} satisfies JournalEntryRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as JournalEntryRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


