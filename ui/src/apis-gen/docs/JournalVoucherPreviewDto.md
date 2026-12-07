
# JournalVoucherPreviewDto


## Properties

Name | Type
------------ | -------------
`token` | string
`suggestions` | [Array&lt;JournalVoucherSuggestionDto&gt;](JournalVoucherSuggestionDto.md)
`accounts` | [Array&lt;JournalVoucherAccountDto&gt;](JournalVoucherAccountDto.md)

## Example

```typescript
import type { JournalVoucherPreviewDto } from ''

// TODO: Update the object below with actual values
const example = {
  "token": null,
  "suggestions": null,
  "accounts": null,
} satisfies JournalVoucherPreviewDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as JournalVoucherPreviewDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


