
# AssistCategoryDto


## Properties

Name | Type
------------ | -------------
`type` | number
`name` | string
`typeText` | string
`builtIn` | boolean
`hierarchical` | boolean
`isEnabled` | boolean
`itemCount` | number
`columns` | [Array&lt;AssistColumnDto&gt;](AssistColumnDto.md)

## Example

```typescript
import type { AssistCategoryDto } from ''

// TODO: Update the object below with actual values
const example = {
  "type": null,
  "name": null,
  "typeText": null,
  "builtIn": null,
  "hierarchical": null,
  "isEnabled": null,
  "itemCount": null,
  "columns": null,
} satisfies AssistCategoryDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AssistCategoryDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


