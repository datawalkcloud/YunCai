
# FaV2DocumentDto


## Properties

Name | Type
------------ | -------------
`id` | string
`docNo` | string
`kind` | number
`status` | number
`period` | number
`lineCount` | number
`impactAmount` | number

## Example

```typescript
import type { FaV2DocumentDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "docNo": null,
  "kind": null,
  "status": null,
  "period": null,
  "lineCount": null,
  "impactAmount": null,
} satisfies FaV2DocumentDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2DocumentDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


