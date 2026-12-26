
# AssistImportRowDto


## Properties

Name | Type
------------ | -------------
`row` | number
`assists` | [Array&lt;AssistRefDto&gt;](AssistRefDto.md)
`amount` | number

## Example

```typescript
import type { AssistImportRowDto } from ''

// TODO: Update the object below with actual values
const example = {
  "row": null,
  "assists": null,
  "amount": null,
} satisfies AssistImportRowDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssistImportRowDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


