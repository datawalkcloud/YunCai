
# FaV2ReportDto


## Properties

Name | Type
------------ | -------------
`kind` | string
`fromPeriod` | number
`toPeriod` | number
`rows` | [Array&lt;FaV2ReportRowDto&gt;](FaV2ReportRowDto.md)
`totalAmount` | number
`rowCount` | number

## Example

```typescript
import type { FaV2ReportDto } from ''

// TODO: Update the object below with actual values
const example = {
  "kind": null,
  "fromPeriod": null,
  "toPeriod": null,
  "rows": null,
  "totalAmount": null,
  "rowCount": null,
} satisfies FaV2ReportDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2ReportDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


