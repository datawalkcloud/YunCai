
# AssistBalanceDto


## Properties

Name | Type
------------ | -------------
`meta` | [LedgerMetaDto](LedgerMetaDto.md)
`assistTypeText` | string
`accounts` | [Array&lt;AssistBalanceAccountDto&gt;](AssistBalanceAccountDto.md)
`view` | [AssistBalanceViewDto](AssistBalanceViewDto.md)

## Example

```typescript
import type { AssistBalanceDto } from ''

// TODO: Update the object below with actual values
const example = {
  "meta": null,
  "assistTypeText": null,
  "accounts": null,
  "view": null,
} satisfies AssistBalanceDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssistBalanceDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


