
# OutstandingListDto


## Properties

Name | Type
------------ | -------------
`assistType` | number
`assistTypeText` | string
`assistItemId` | string
`assistItemCode` | string
`assistItemName` | string
`totalUnsettled` | number
`entries` | [Array&lt;OutstandingEntryDto&gt;](OutstandingEntryDto.md)

## Example

```typescript
import type { OutstandingListDto } from ''

// TODO: Update the object below with actual values
const example = {
  "assistType": null,
  "assistTypeText": null,
  "assistItemId": null,
  "assistItemCode": null,
  "assistItemName": null,
  "totalUnsettled": null,
  "entries": null,
} satisfies OutstandingListDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as OutstandingListDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


