
# CopyAccountSetResultDto


## Properties

Name | Type
------------ | -------------
`accountSet` | [AccountSetDto](AccountSetDto.md)
`mode` | number
`copied` | { [key: string]: number; }
`totalRows` | number

## Example

```typescript
import type { CopyAccountSetResultDto } from ''

// TODO: Update the object below with actual values
const example = {
  "accountSet": null,
  "mode": null,
  "copied": null,
  "totalRows": null,
} satisfies CopyAccountSetResultDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as CopyAccountSetResultDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


