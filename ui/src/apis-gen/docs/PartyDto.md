
# PartyDto


## Properties

Name | Type
------------ | -------------
`name` | string
`taxNo` | string

## Example

```typescript
import type { PartyDto } from ''

// TODO: Update the object below with actual values
const example = {
  "name": null,
  "taxNo": null,
} satisfies PartyDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as PartyDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


