
# FaV2CardListDto


## Properties

Name | Type
------------ | -------------
`items` | [Array&lt;FaV2CardDto&gt;](FaV2CardDto.md)
`total` | number
`page` | number
`pageSize` | number

## Example

```typescript
import type { FaV2CardListDto } from ''

// TODO: Update the object below with actual values
const example = {
  "items": null,
  "total": null,
  "page": null,
  "pageSize": null,
} satisfies FaV2CardListDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2CardListDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


