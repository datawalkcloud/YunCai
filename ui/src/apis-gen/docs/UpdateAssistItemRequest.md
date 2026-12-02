
# UpdateAssistItemRequest


## Properties

Name | Type
------------ | -------------
`name` | string
`contact` | string
`remark` | string
`extraAttributes` | [Array&lt;AssistAttributeItem&gt;](AssistAttributeItem.md)

## Example

```typescript
import type { UpdateAssistItemRequest } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "contact": null,
  "remark": null,
  "extraAttributes": null,
} satisfies UpdateAssistItemRequest

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as UpdateAssistItemRequest
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


